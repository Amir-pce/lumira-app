using System.Security.Cryptography;
using Lumira.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Lumira.Web.Booking;

public record BookingDraft(
    int ServiceId, int? SpecialistId, DateTime StartsAt, string? Name, string? Phone, string? Note);

public record FreeSlot(string Time, List<int> SpecialistIds);
public record FreeDay(DateOnly Date, List<FreeSlot> Slots);

public class BookingService(AppDb db, SalonClock clock)
{
    private const int MaxOpenBookingsPerPhone = 3;

    // No pairs that look or sound alike (0/O, 1/I/L, 8/B, 5/S, 2/Z): it gets read out over the phone.
    private const string CodeAlphabet = "ACDEFGHJKMNPQRTUVWXY34679";

    // ------------------------------------------------------------------ availability

    public async Task<List<FreeDay>> FindFreeAsync(int serviceId, int? specialistId, CancellationToken ct)
    {
        var salon = await db.Salons.AsNoTracking().SingleAsync(ct);
        var service = await ActiveServiceAsync(serviceId, ct);
        var specialists = Candidates(service, specialistId);

        var from = clock.Today;
        var to = from.AddDays(salon.DaysAhead);
        var taken = await TakenAsync(from.ToDateTime(default), to.AddDays(1).ToDateTime(default), null, ct);
        var earliest = clock.Now.AddMinutes(salon.MinNoticeMinutes);

        var days = new List<FreeDay>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var byTime = new SortedDictionary<TimeOnly, List<int>>();
            foreach (var person in specialists)
                foreach (var time in FreeFor(person, day, service.DurationMinutes, salon.SlotStepMinutes, taken, earliest))
                {
                    if (!byTime.TryGetValue(time, out var ids)) byTime[time] = ids = [];
                    ids.Add(person.Id);
                }
            days.Add(new(day, [.. byTime.Select(s => new FreeSlot(s.Key.ToString("HH:mm"), s.Value))]));
        }
        return days;
    }

    private static List<TimeOnly> FreeFor(
        Specialist person, DateOnly day, int duration, int step, ILookup<int?, Span> taken, DateTime earliest) =>
        Slots.Free(day, duration, step,
            person.Hours.Where(h => h.Day == day.DayOfWeek).Select(h => (h.Start, h.End)),
            [.. taken[person.Id], .. taken[null]], earliest);

    /// <summary>Everything that blocks time, keyed by specialist. The null key blocks everyone.</summary>
    private async Task<ILookup<int?, Span>> TakenAsync(DateTime from, DateTime to, int? exceptAppointment, CancellationToken ct)
    {
        var booked = await db.Appointments.AsNoTracking()
            .Where(a => a.StartsAt < to && a.EndsAt > from && a.Status != AppointmentStatus.Cancelled && a.Id != exceptAppointment)
            .Select(a => new { SpecialistId = (int?)a.SpecialistId, a.StartsAt, a.EndsAt }).ToListAsync(ct);
        var closed = await db.Closures.AsNoTracking()
            .Where(c => c.StartsAt < to && c.EndsAt > from)
            .Select(c => new { c.SpecialistId, c.StartsAt, c.EndsAt }).ToListAsync(ct);
        return booked.Concat(closed).ToLookup(x => x.SpecialistId, x => new Span(x.StartsAt, x.EndsAt));
    }

    // ------------------------------------------------------------------ booking

    /// <summary>
    /// Books a slot. Staff may book past the online rules (short notice, outside hours) because
    /// they are standing in the salon, but nobody may book over an existing appointment.
    /// </summary>
    public async Task<Appointment> BookAsync(BookingDraft draft, AppointmentSource source, CancellationToken ct)
    {
        var name = Clean(draft.Name, 80);
        if (name is null || name.Length < 2) throw new UserError("نام و نام خانوادگی را وارد کنید.");
        var phone = Phone.Normalise(draft.Phone)
            ?? throw new UserError("شماره‌ی موبایل درست نیست. نمونه: 09123456789");
        var online = source == AppointmentSource.Online;

        var salon = await db.Salons.AsNoTracking().SingleAsync(ct);
        var service = await ActiveServiceAsync(draft.ServiceId, ct);
        var candidates = Candidates(service, draft.SpecialistId);
        var startsAt = ToMinute(draft.StartsAt);
        var slot = new Span(startsAt, startsAt.AddMinutes(service.DurationMinutes));

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockDayAsync(startsAt, ct);

        var now = clock.Now;
        if (online && await db.Appointments.CountAsync(a => a.Phone == phone && a.StartsAt > now &&
                (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed), ct) >= MaxOpenBookingsPerPhone)
            throw new UserError("با این شماره سه نوبت باز دارید. برای نوبت بیشتر با سالن تماس بگیرید.", 409);

        var day = DateOnly.FromDateTime(startsAt);
        var taken = await TakenAsync(day.ToDateTime(default), day.AddDays(1).ToDateTime(default), null, ct);
        bool IsFree(Specialist p) => online
            ? day <= clock.Today.AddDays(salon.DaysAhead) &&
              FreeFor(p, day, service.DurationMinutes, salon.SlotStepMinutes, taken, now.AddMinutes(salon.MinNoticeMinutes))
                  .Contains(TimeOnly.FromDateTime(startsAt))
            : !taken[p.Id].Concat(taken[null]).Any(slot.Overlaps);

        // With no preference, the quieter specialist of the day gets the booking.
        var person = candidates.Where(IsFree).OrderBy(p => taken[p.Id].Count()).ThenBy(p => p.SortOrder).FirstOrDefault()
            ?? throw new UserError(online
                ? "این ساعت دیگر آزاد نیست. یک ساعت دیگر انتخاب کنید."
                : "این بازه با نوبت یا تعطیلی دیگری تداخل دارد.", 409);

        var appointment = new Appointment
        {
            Code = await NewCodeAsync(ct),
            CustomerName = name,
            Phone = phone,
            ServiceId = service.Id,
            SpecialistId = person.Id,
            StartsAt = slot.Start,
            EndsAt = slot.End,
            PriceToman = service.PriceToman,
            Source = source,
            Status = !online || salon.AutoConfirm ? AppointmentStatus.Confirmed : AppointmentStatus.Pending,
            CustomerNote = online ? Clean(draft.Note, 500) : null,
            StaffNote = online ? null : Clean(draft.Note, 500),
            CreatedAt = now
        };
        db.Appointments.Add(appointment);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        db.Entry(appointment).State = EntityState.Detached;
        appointment.Service = service;
        appointment.Specialist = person;
        return appointment;
    }

    /// <summary>Moves a booking, keeping its length. Also used to re-check the slot of a revived one.</summary>
    public async Task MoveAsync(Appointment appointment, DateTime startsAt, int specialistId, CancellationToken ct)
    {
        startsAt = ToMinute(startsAt);
        var slot = new Span(startsAt, startsAt + (appointment.EndsAt - appointment.StartsAt));
        if (!await db.Specialists.AnyAsync(s => s.Id == specialistId, ct)) throw new UserError("متخصص پیدا نشد.", 404);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockDayAsync(startsAt, ct);
        var taken = await TakenAsync(startsAt.Date, startsAt.Date.AddDays(1), appointment.Id, ct);
        if (taken[specialistId].Concat(taken[null]).Any(slot.Overlaps))
            throw new UserError("این بازه با نوبت یا تعطیلی دیگری تداخل دارد.", 409);
        (appointment.StartsAt, appointment.EndsAt, appointment.SpecialistId) = (slot.Start, slot.End, specialistId);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    // ------------------------------------------------------------------ the customer's own booking

    public async Task<Appointment> FindForCustomerAsync(string? code, string? phone, CancellationToken ct)
    {
        var cleanCode = Phone.LatinDigits(code).Trim().ToUpperInvariant();
        var cleanPhone = Phone.Normalise(phone);
        return await db.Appointments.Include(a => a.Service).Include(a => a.Specialist)
                .SingleOrDefaultAsync(a => a.Code == cleanCode && a.Phone == cleanPhone, ct)
            ?? throw new UserError("نوبتی با این کد و شماره پیدا نشد. هر دو را دوباره نگاه کنید.", 404);
    }

    public async Task<bool> CanCancelAsync(Appointment a, CancellationToken ct)
    {
        var notice = await db.Salons.Select(s => s.CancelNoticeHours).SingleAsync(ct);
        return a.Status is AppointmentStatus.Pending or AppointmentStatus.Confirmed && a.StartsAt >= clock.Now.AddHours(notice);
    }

    public async Task CancelByCustomerAsync(Appointment a, CancellationToken ct)
    {
        if (!await CanCancelAsync(a, ct))
            throw new UserError("این نوبت را دیگر نمی‌شود آنلاین لغو کرد. با سالن تماس بگیرید.", 409);
        a.Status = AppointmentStatus.Cancelled;
        await db.SaveChangesAsync(ct);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// Two people can press "book" on the same slot in the same second. Checking and inserting
    /// has to be one step, so bookings for a day go through one at a time. The lock is released
    /// with the transaction.
    /// </summary>
    private Task LockDayAsync(DateTime day, CancellationToken ct)
    {
        var resource = $"lumira:{day:yyyyMMdd}";
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
            IF @result < 0 THROW 50000, 'Could not lock the day for booking.', 1;
            """, ct);
    }

    private async Task<Service> ActiveServiceAsync(int id, CancellationToken ct) =>
        await db.Services.AsNoTracking().Include(s => s.Specialists).ThenInclude(p => p.Hours).AsSplitQuery()
            .SingleOrDefaultAsync(s => s.Id == id && s.IsActive, ct)
        ?? throw new UserError("این خدمت دیگر ارائه نمی‌شود.", 404);

    private static List<Specialist> Candidates(Service service, int? specialistId)
    {
        var people = service.Specialists.Where(p => p.IsActive && (specialistId is null || p.Id == specialistId)).ToList();
        return people.Count > 0 ? people : throw new UserError("این متخصص این خدمت را انجام نمی‌دهد.");
    }

    private async Task<string> NewCodeAsync(CancellationToken ct)
    {
        while (true)
        {
            var code = RandomNumberGenerator.GetString(CodeAlphabet, 6);
            if (!await db.Appointments.AnyAsync(a => a.Code == code, ct)) return code;
        }
    }

    private static DateTime ToMinute(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);

    private static string? Clean(string? value, int max)
    {
        value = value?.Trim();
        return string.IsNullOrEmpty(value) ? null : value.Length > max ? value[..max] : value;
    }
}
