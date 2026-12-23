using System.Globalization;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Lumira.Web.Booking;
using Lumira.Web.Data;
using Lumira.Web.Site;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Lumira.Web.Endpoints;

public record LoginRequest(string? Password);
public record PasswordRequest(string? Current, string? Next);
public record StaffBookingRequest(int ServiceId, int SpecialistId, DateTime StartsAt, string? Name, string? Phone, string? Note);
/// <param name="Seen">The status on the screen when the button was pressed.</param>
public record AppointmentPatch(AppointmentStatus? Status, string? StaffNote, DateTime? StartsAt, int? SpecialistId, AppointmentStatus? Seen);
public record SearchRequest(string? Query);
public record ServiceRequest(string? Name, string? Category, string? Description, int DurationMinutes, long PriceToman, int SortOrder, bool IsActive);
public record HoursRequest(int Day, string Start, string End);
public record SpecialistRequest(string? Name, string? Title, int SortOrder, bool IsActive, List<int>? ServiceIds, List<HoursRequest>? Hours);
public record ClosureRequest(int? SpecialistId, DateTime StartsAt, DateTime EndsAt, string? Reason);
public record PhotoRequest(PhotoPlace Place, string? Title, int? ServiceId, int? SpecialistId, int SortOrder, bool IsVisible);
public record SalonRequest(string? Name, string? LatinName, string? Phone, string? Address, string? Instagram, string? WhatsApp, string? MapUrl, string? About,
    int SlotStepMinutes, int DaysAhead, int MinNoticeMinutes, int CancelNoticeHours, bool AutoConfirm);

public record AppointmentRow(int Id, string Code, string CustomerName, string Phone, int ServiceId, string Service, int SpecialistId,
    string Specialist, DateTime StartsAt, DateTime EndsAt, long PriceToman, AppointmentStatus Status, AppointmentSource Source,
    string? CustomerNote, string? StaffNote);

public static class AdminEndpoints
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/login", async (LoginRequest r, AppDb db, HttpContext http, CancellationToken ct) =>
        {
            var salon = await db.Salons.AsNoTracking().SingleAsync(ct);
            if (!Matches(salon, r.Password)) throw new UserError("رمز درست نیست.", 401);
            await SignInAsync(http, salon);
            return Results.NoContent();
        }).RequireRateLimiting("login");

        var admin = app.MapGroup("/api/admin").RequireAuthorization();

        admin.MapPost("/logout", async (HttpContext http) => { await http.SignOutAsync(); return Results.NoContent(); });

        admin.MapPost("/password", async (PasswordRequest r, AppDb db, HttpContext http, CancellationToken ct) =>
        {
            var salon = await db.Salons.SingleAsync(ct);
            if (!Matches(salon, r.Current)) throw new UserError("رمز فعلی درست نیست.");
            if ((r.Next ?? "").Length < 8) throw new UserError("رمز تازه باید دست‌کم ۸ نویسه باشد.");
            salon.AdminPasswordHash = new PasswordHasher<Salon>().HashPassword(salon, r.Next!);
            await db.SaveChangesAsync(ct);
            await SignInAsync(http, salon); // this device stays in; every other one is signed out
            return Results.NoContent();
        }).RequireRateLimiting("login");

        MapDiary(admin);
        MapCatalogue(admin);
        MapPhotos(admin);
    }

    /// <summary>
    /// The cookie carries a fingerprint of the password it was issued for, so changing the
    /// password signs out everyone who knew the old one.
    /// </summary>
    private static string Fingerprint(Salon salon) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(salon.AdminPasswordHash)));

    private static Task SignInAsync(HttpContext http, Salon salon) => http.SignInAsync(
        new ClaimsPrincipal(new ClaimsIdentity([new("password", Fingerprint(salon))], CookieAuthenticationDefaults.AuthenticationScheme)),
        new() { IsPersistent = true });

    public static async Task CheckStillValidAsync(CookieValidatePrincipalContext context)
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDb>();
        var salon = await db.Salons.AsNoTracking().SingleAsync(context.HttpContext.RequestAborted);
        if (context.Principal?.FindFirstValue("password") != Fingerprint(salon)) context.RejectPrincipal();
    }

    private static bool Matches(Salon salon, string? password) =>
        new PasswordHasher<Salon>().VerifyHashedPassword(salon, salon.AdminPasswordHash, password ?? "") != PasswordVerificationResult.Failed;

    // ------------------------------------------------------------------ diary

    private static void MapDiary(RouteGroupBuilder admin)
    {
        admin.MapGet("/summary", async (AppDb db, SalonClock clock, CancellationToken ct) =>
        {
            var today = clock.Now.Date;
            var tomorrow = today.AddDays(1);
            var month = today.AddDays(1 - new PersianCalendar().GetDayOfMonth(today));
            var done = db.Appointments.Where(a => a.StartsAt >= month && a.StartsAt < tomorrow && a.Status == AppointmentStatus.Done);
            return new
            {
                Today = clock.Today, Now = clock.Now.ToString("HH:mm"),
                TodayCount = await db.Appointments.CountAsync(a => a.StartsAt >= today && a.StartsAt < tomorrow && a.Status != AppointmentStatus.Cancelled, ct),
                Pending = await db.Appointments.CountAsync(a => a.Status == AppointmentStatus.Pending && a.StartsAt >= today.AddDays(-UnansweredDays), ct),
                MonthDone = await done.CountAsync(ct),
                MonthIncome = await done.SumAsync(a => a.PriceToman, ct),
                MonthNoShow = await db.Appointments.CountAsync(a => a.StartsAt >= month && a.Status == AppointmentStatus.NoShow, ct)
            };
        });

        admin.MapGet("/day/{date}", async (DateOnly date, AppDb db, CancellationToken ct) =>
        {
            var from = date.ToDateTime(default);
            var to = from.AddDays(1);
            var appointments = await Rows(db.Appointments.Where(a => a.StartsAt >= from && a.StartsAt < to)).ToListAsync(ct);
            var busy = appointments.Select(a => a.SpecialistId).ToHashSet();
            var team = await db.Specialists.AsNoTracking().Include(p => p.Hours).Where(p => p.IsActive || busy.Contains(p.Id))
                .OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync(ct);
            var closures = await db.Closures.AsNoTracking().Where(c => c.StartsAt < to && c.EndsAt > from).ToListAsync(ct);
            return new
            {
                Date = date, Appointments = appointments,
                Team = team.Select(p => new
                {
                    p.Id, p.Name,
                    Hours = p.Hours.Where(h => h.Day == date.DayOfWeek).OrderBy(h => h.Start)
                        .Select(h => new { Start = h.Start.ToString("HH:mm"), End = h.End.ToString("HH:mm") })
                }),
                Closures = closures.Select(c => new { c.Id, c.SpecialistId, c.StartsAt, c.EndsAt, c.Reason })
            };
        });

        admin.MapGet("/pending", (AppDb db, SalonClock clock, CancellationToken ct) =>
        {
            var since = clock.Now.Date.AddDays(-UnansweredDays);
            return Rows(db.Appointments.Where(a => a.Status == AppointmentStatus.Pending && a.StartsAt >= since)).ToListAsync(ct);
        });

        admin.MapPost("/search", async (SearchRequest r, AppDb db, CancellationToken ct) =>
        {
            var q = Persian.Letters(Phone.LatinDigits(r.Query)).Trim();
            // Numbers get pasted as +98 912 345 6789 or 0912-345-6789.
            if (q.Length > 0 && q.All(c => char.IsAsciiDigit(c) || c is ' ' or '-' or '+' or '(' or ')'))
                q = Phone.Normalise(q) ?? string.Concat(q.Where(char.IsAsciiDigit));
            if (q.Length < 3) throw new UserError("دست‌کم سه حرف یا رقم بنویسید.");
            var code = q.ToUpperInvariant();
            return await db.Appointments.Where(a => a.Phone.Contains(q) || a.CustomerName.Contains(q) || a.Code == code)
                .OrderByDescending(a => a.StartsAt).Take(50).Select(Row).ToListAsync(ct);
        });

        admin.MapPost("/appointments", async (StaffBookingRequest r, BookingService booking, CancellationToken ct) =>
        {
            var a = await booking.BookAsync(new(r.ServiceId, r.SpecialistId, r.StartsAt, r.Name, r.Phone, r.Note), AppointmentSource.Staff, ct);
            return Results.Created((string?)null, new { a.Id, a.Code });
        });

        admin.MapPatch("/appointments/{id:int}", async (int id, AppointmentPatch r, AppDb db, BookingService booking, CancellationToken ct) =>
        {
            var a = await db.Appointments.FindAsync([id], ct) ?? throw new UserError("نوبت پیدا نشد.", 404);
            // A panel left open may still offer "confirm" on a booking its owner has cancelled since.
            if (r.Seen is { } seen && seen != a.Status && (r.Status is not null || r.StartsAt is not null || r.SpecialistId is not null))
                throw new UserError("وضعیت این نوبت عوض شده است. برنامه تازه شد؛ دوباره نگاه کنید.", 409);
            if (r.StaffNote is not null) a.StaffNote = Optional(r.StaffNote, 500);

            // Bringing a cancelled booking back has to re-check the slot: someone may have taken it.
            var revives = a.Status == AppointmentStatus.Cancelled && r.Status is not null and not AppointmentStatus.Cancelled;
            if (r.Status is { } status) a.Status = status;
            if (r.StartsAt is not null || r.SpecialistId is not null || revives)
                await booking.MoveAsync(a, r.StartsAt ?? a.StartsAt, r.SpecialistId ?? a.SpecialistId, ct);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    /// <summary>A booking nobody answered stays in the waiting list this long after its day, so it can still be marked done or missed.</summary>
    private const int UnansweredDays = 7;

    private static readonly Expression<Func<Appointment, AppointmentRow>> Row = a =>
        new AppointmentRow(a.Id, a.Code, a.CustomerName, a.Phone, a.ServiceId, a.Service.Name, a.SpecialistId, a.Specialist.Name,
            a.StartsAt, a.EndsAt, a.PriceToman, a.Status, a.Source, a.CustomerNote, a.StaffNote);

    private static IQueryable<AppointmentRow> Rows(IQueryable<Appointment> source) => source.OrderBy(a => a.StartsAt).Select(Row);

    // ------------------------------------------------------------------ services, team, closures, settings

    private static void MapCatalogue(RouteGroupBuilder admin)
    {
        admin.MapGet("/services", (AppDb db, CancellationToken ct) => db.Services.AsNoTracking()
            .OrderByDescending(s => s.IsActive).ThenBy(s => s.SortOrder)
            .Select(s => new { s.Id, s.Name, s.Category, s.Description, s.DurationMinutes, s.PriceToman, s.SortOrder, s.IsActive }).ToListAsync(ct));

        admin.MapPost("/services", async (ServiceRequest r, AppDb db, CancellationToken ct) =>
        {
            var s = new Service();
            Apply(s, r);
            db.Services.Add(s);
            await db.SaveChangesAsync(ct);
            return Results.Created((string?)null, new { s.Id });
        });

        admin.MapPut("/services/{id:int}", async (int id, ServiceRequest r, AppDb db, CancellationToken ct) =>
        {
            Apply(await db.Services.FindAsync([id], ct) ?? throw new UserError("خدمت پیدا نشد.", 404), r);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapGet("/specialists", async (AppDb db, CancellationToken ct) =>
            (await db.Specialists.AsNoTracking().Include(p => p.Hours).Include(p => p.Services).AsSplitQuery()
                .OrderByDescending(p => p.IsActive).ThenBy(p => p.SortOrder).ToListAsync(ct))
            .Select(p => new
            {
                p.Id, p.Name, p.Title, p.SortOrder, p.IsActive, ServiceIds = p.Services.Select(s => s.Id),
                Hours = p.Hours.OrderBy(h => h.Start).Select(h => new { Day = (int)h.Day, Start = h.Start.ToString("HH:mm"), End = h.End.ToString("HH:mm") })
            }));

        admin.MapPost("/specialists", async (SpecialistRequest r, AppDb db, CancellationToken ct) =>
        {
            var p = new Specialist();
            await ApplyAsync(p, r, db, ct);
            db.Specialists.Add(p);
            await db.SaveChangesAsync(ct);
            return Results.Created((string?)null, new { p.Id });
        });

        admin.MapPut("/specialists/{id:int}", async (int id, SpecialistRequest r, AppDb db, SalonClock clock, CancellationToken ct) =>
        {
            var p = await db.Specialists.Include(x => x.Hours).Include(x => x.Services).AsSplitQuery().SingleOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new UserError("متخصص پیدا نشد.", 404);
            await ApplyAsync(p, r, db, ct);
            await db.SaveChangesAsync(ct);
            // Switching someone off does not cancel anyone either.
            var now = clock.Now;
            return Results.Ok(new
            {
                Affected = p.IsActive ? 0 : await db.Appointments.CountAsync(a => a.SpecialistId == id && a.StartsAt > now &&
                    (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed), ct)
            });
        });

        admin.MapGet("/closures", (AppDb db, SalonClock clock, CancellationToken ct) =>
        {
            var today = clock.Now.Date;
            return db.Closures.AsNoTracking().Where(c => c.EndsAt >= today).OrderBy(c => c.StartsAt)
                .Select(c => new { c.Id, c.SpecialistId, Specialist = c.Specialist != null ? c.Specialist.Name : null, c.StartsAt, c.EndsAt, c.Reason })
                .ToListAsync(ct);
        });

        admin.MapPost("/closures", async (ClosureRequest r, AppDb db, CancellationToken ct) =>
        {
            if (r.EndsAt <= r.StartsAt) throw new UserError("پایان تعطیلی باید بعد از شروع آن باشد.");
            if (r.SpecialistId is not null && !await db.Specialists.AnyAsync(p => p.Id == r.SpecialistId, ct)) throw new UserError("متخصص پیدا نشد.", 404);
            db.Closures.Add(new() { SpecialistId = r.SpecialistId, StartsAt = r.StartsAt, EndsAt = r.EndsAt, Reason = Optional(r.Reason, 200) });
            await db.SaveChangesAsync(ct);
            // Closing time does not cancel anyone. Say how many bookings now need a phone call.
            var affected = await db.Appointments.CountAsync(a => a.StartsAt < r.EndsAt && a.EndsAt > r.StartsAt &&
                (r.SpecialistId == null || a.SpecialistId == r.SpecialistId) &&
                (a.Status == AppointmentStatus.Pending || a.Status == AppointmentStatus.Confirmed), ct);
            return Results.Created((string?)null, new { Affected = affected });
        });

        admin.MapDelete("/closures/{id:int}", async (int id, AppDb db, CancellationToken ct) =>
        {
            await db.Closures.Where(c => c.Id == id).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });

        admin.MapGet("/settings", (AppDb db, CancellationToken ct) => db.Salons.AsNoTracking()
            .Select(s => new { s.Name, s.LatinName, s.Phone, s.Address, s.Instagram, s.WhatsApp, s.MapUrl, s.About, s.SlotStepMinutes, s.DaysAhead, s.MinNoticeMinutes, s.CancelNoticeHours, s.AutoConfirm })
            .SingleAsync(ct));

        admin.MapPut("/settings", async (SalonRequest r, AppDb db, CancellationToken ct) =>
        {
            if (r.SlotStepMinutes is not (15 or 30 or 45 or 60)) throw new UserError("فاصله‌ی نوبت‌ها باید ۱۵، ۳۰، ۴۵ یا ۶۰ دقیقه باشد.");
            if (r.DaysAhead is < 1 or > 90) throw new UserError("رزرو آنلاین را بین ۱ تا ۹۰ روز جلوتر باز بگذارید.");
            if (r.MinNoticeMinutes is < 0 or > 10080 || r.CancelNoticeHours is < 0 or > 168) throw new UserError("مهلت‌ها حداکثر یک هفته‌اند.");
            var s = await db.Salons.SingleAsync(ct);
            s.Name = Need(r.Name, 80, "نام سالن");
            s.LatinName = Optional(r.LatinName, 24);
            if (s.LatinName is not null && !s.LatinName.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '&' or '\'' or '.'))
                throw new UserError("نام انگلیسی را فقط با حروف انگلیسی بنویسید.");
            s.Phone = Phone.LatinDigits(Need(r.Phone, 20, "تلفن سالن"));
            if (!s.Phone.All(c => char.IsAsciiDigit(c) || c is ' ' or '-' or '+' or '(' or ')') || s.Phone.Count(char.IsAsciiDigit) is < 4 or > 13)
                throw new UserError("یک شماره‌ی تلفن بنویسید، فقط با رقم. نمونه: 02122334455");
            s.Address = Need(r.Address, 300, "نشانی");
            s.Instagram = Handle(r.Instagram);
            s.WhatsApp = string.IsNullOrWhiteSpace(r.WhatsApp) ? null
                : Phone.Normalise(r.WhatsApp) ?? throw new UserError("شماره‌ی واتساپ درست نیست. نمونه: 09123456789");
            s.MapUrl = Optional(r.MapUrl, 500);
            if (s.MapUrl is not null && !(Uri.TryCreate(s.MapUrl, UriKind.Absolute, out var map) && map.Scheme is "https" or "http"))
                throw new UserError("پیوند نقشه باید با https:// شروع شود. آن را از «اشتراک‌گذاری» در نقشه کپی کنید.");
            s.About = Optional(r.About, 1500);
            (s.SlotStepMinutes, s.DaysAhead, s.MinNoticeMinutes, s.CancelNoticeHours, s.AutoConfirm) =
                (r.SlotStepMinutes, r.DaysAhead, r.MinNoticeMinutes, r.CancelNoticeHours, r.AutoConfirm);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    // ------------------------------------------------------------------ photos

    private static void MapPhotos(RouteGroupBuilder admin)
    {
        admin.MapGet("/photos", (AppDb db, CancellationToken ct) => db.Photos.AsNoTracking()
            .OrderBy(p => p.Place).ThenBy(p => p.SortOrder).ThenByDescending(p => p.Id)
            .Select(p => new { p.Id, p.Place, Url = p.Src + "-s." + p.Ext, p.Title, p.ServiceId, p.SpecialistId, p.SortOrder, p.IsVisible, IsSample = p.Credit != null })
            .ToListAsync(ct));

        // The form is read by hand: the panel's cookie is SameSite=Strict, so no other site can send this.
        admin.MapPost("/photos", async (HttpRequest http, AppDb db, PhotoStore store, CancellationToken ct) =>
        {
            if (!http.HasFormContentType) throw new UserError("یک عکس انتخاب کنید.");
            var form = await http.ReadFormAsync(ct);
            int? Number(string name) => int.TryParse(form[name], CultureInfo.InvariantCulture, out var n) ? n : null;
            if (Number("width") is not (> 0 and <= 4000) || Number("height") is not (> 0 and <= 4000)) throw new UserError("اندازه‌ی عکس درست نیست.");
            if (!Enum.TryParse<PhotoPlace>(form["place"], out var place) || !Enum.IsDefined(place)) throw new UserError("جای عکس را انتخاب کنید.");

            var photo = new Photo { Width = Number("width")!.Value, Height = Number("height")!.Value };
            await ApplyAsync(photo, new(place, form["title"], Number("serviceId"), Number("specialistId"), Number("sortOrder") ?? 0, true), db, ct);
            (photo.Src, photo.Ext) = await store.SaveAsync(form.Files["large"], form.Files["small"], ct);
            db.Photos.Add(photo);
            await db.SaveChangesAsync(ct);
            return Results.Created((string?)null, new { photo.Id });
        });

        admin.MapPut("/photos/{id:int}", async (int id, PhotoRequest r, AppDb db, CancellationToken ct) =>
        {
            await ApplyAsync(await db.Photos.FindAsync([id], ct) ?? throw new UserError("عکس پیدا نشد.", 404), r, db, ct);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapDelete("/photos/{id:int}", async (int id, AppDb db, PhotoStore store, CancellationToken ct) =>
        {
            if (await db.Photos.FindAsync([id], ct) is not { } photo) return Results.NoContent();
            db.Photos.Remove(photo);
            await db.SaveChangesAsync(ct);
            store.Delete(photo);
            return Results.NoContent();
        });
    }

    private static async Task ApplyAsync(Photo p, PhotoRequest r, AppDb db, CancellationToken ct)
    {
        if (r.Place == PhotoPlace.Team && !await db.Specialists.AnyAsync(x => x.Id == r.SpecialistId, ct)) throw new UserError("این عکس مال کدام متخصص است؟");
        if (r.ServiceId is not null && !await db.Services.AnyAsync(x => x.Id == r.ServiceId, ct)) throw new UserError("خدمت پیدا نشد.");
        p.Title = Need(r.Title, 120, "توضیح عکس");
        (p.Place, p.ServiceId, p.SpecialistId, p.SortOrder, p.IsVisible) =
            (r.Place, r.ServiceId, r.Place == PhotoPlace.Team ? r.SpecialistId : null, r.SortOrder, r.IsVisible);
    }

    private static void Apply(Service s, ServiceRequest r)
    {
        if (r.DurationMinutes is < 5 or > 720) throw new UserError("مدت خدمت باید بین ۵ دقیقه تا ۱۲ ساعت باشد.");
        if (r.PriceToman < 0) throw new UserError("قیمت نمی‌تواند منفی باشد.");
        s.Name = Need(r.Name, 80, "نام خدمت");
        s.Category = Need(r.Category, 40, "دسته");
        s.Description = Optional(r.Description, 300);
        (s.DurationMinutes, s.PriceToman, s.SortOrder, s.IsActive) = (r.DurationMinutes, r.PriceToman, r.SortOrder, r.IsActive);
    }

    private static async Task ApplyAsync(Specialist p, SpecialistRequest r, AppDb db, CancellationToken ct)
    {
        p.Name = Need(r.Name, 80, "نام متخصص");
        p.Title = Need(r.Title, 120, "تخصص");
        (p.SortOrder, p.IsActive) = (r.SortOrder, r.IsActive);

        var hours = (r.Hours ?? []).Select(h =>
        {
            if (h.Day is < 0 or > 6 || !TimeOnly.TryParse(h.Start, CultureInfo.InvariantCulture, out var start) ||
                !TimeOnly.TryParse(h.End, CultureInfo.InvariantCulture, out var end) || end <= start)
                throw new UserError("ساعت پایان هر بازه باید بعد از شروع آن باشد.");
            return new WorkingHours { Day = (DayOfWeek)h.Day, Start = start, End = end };
        }).OrderBy(h => h.Day).ThenBy(h => h.Start).ToList();
        if (hours.Zip(hours.Skip(1)).Any(x => x.First.Day == x.Second.Day && x.Second.Start < x.First.End))
            throw new UserError("دو بازه‌ی کاری در یک روز روی هم افتاده‌اند.");

        db.WorkingHours.RemoveRange(p.Hours);
        p.Hours = hours;
        p.Services.Clear();
        p.Services.AddRange(await db.Services.Where(s => (r.ServiceIds ?? new()).Contains(s.Id)).ToListAsync(ct));
    }

    private static string Need(string? value, int max, string label)
    {
        value = Persian.Letters(value ?? "").Trim();
        if (value.Length == 0) throw new UserError($"{label} را وارد کنید.");
        return value.Length <= max ? value : throw new UserError($"{label} خیلی بلند است.");
    }

    /// <summary>The account name, from whatever was pasted: name, @name or the address of the page.</summary>
    private static string? Handle(string? value)
    {
        value = value?.Trim().Split('?')[0].TrimEnd('/').Split('/')[^1].TrimStart('@');
        if (string.IsNullOrEmpty(value)) return null;
        return value.Length <= 30 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_') ? value
            : throw new UserError("نام اینستاگرام درست نیست. نمونه: lumira.salon");
    }

    private static string? Optional(string? value, int max)
    {
        value = Persian.Letters(value ?? "").Trim();
        return value.Length == 0 ? null : value[..Math.Min(value.Length, max)];
    }
}
