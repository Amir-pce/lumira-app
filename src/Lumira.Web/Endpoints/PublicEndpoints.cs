using Lumira.Web.Booking;
using Lumira.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Lumira.Web.Endpoints;

public record BookRequest(int ServiceId, int? SpecialistId, DateTime StartsAt, string? Name, string? Phone, string? Note, string? Website);
public record MyBookingRequest(string? Code, string? Phone);

public static class PublicEndpoints
{
    public static void MapPublic(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/salon", async (AppDb db, SalonClock clock, CancellationToken ct) =>
        {
            var salon = await db.Salons.AsNoTracking().SingleAsync(ct);
            var services = await db.Services.AsNoTracking().Where(s => s.IsActive && s.Specialists.Any(p => p.IsActive))
                .OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
                .Select(s => new { s.Id, s.Name, s.Category, s.Description, s.DurationMinutes, s.PriceToman }).ToListAsync(ct);
            var team = await db.Specialists.AsNoTracking().Include(p => p.Hours).Include(p => p.Services).AsSplitQuery()
                .Where(p => p.IsActive).OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync(ct);
            return new
            {
                salon.Name, salon.Phone, salon.Address, salon.Instagram, salon.CancelNoticeHours, salon.AutoConfirm,
                Today = clock.Today, Services = services,
                Team = team.Select(p => new
                {
                    p.Id, p.Name, p.Title, ServiceIds = p.Services.Where(s => s.IsActive).Select(s => s.Id),
                    Hours = p.Hours.OrderBy(h => h.Start)
                        .Select(h => new { Day = (int)h.Day, Start = h.Start.ToString("HH:mm"), End = h.End.ToString("HH:mm") })
                })
            };
        });

        api.MapGet("/availability", (int serviceId, int? specialistId, BookingService booking, CancellationToken ct) =>
            booking.FindFreeAsync(serviceId, specialistId, ct));

        app.MapGet("/robots.txt", (HttpRequest r) => $"User-agent: *\nDisallow: /admin/\nSitemap: {r.Scheme}://{r.Host}/sitemap.xml\n");
        app.MapGet("/sitemap.xml", (HttpRequest r) => Results.Text(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">" +
            string.Concat(new[] { "", "services", "gallery", "booking", "about", "contact" }.Select(p => $"<url><loc>{r.Scheme}://{r.Host}/{p}</loc></url>")) +
            "</urlset>", "application/xml"));

        var limited = api.MapGroup("/bookings").RequireRateLimiting("booking");

        limited.MapPost("/", async (BookRequest r, BookingService booking, CancellationToken ct) =>
        {
            // Hidden field: people never see it, form-filling bots do.
            if (!string.IsNullOrEmpty(r.Website)) throw new UserError("ثبت نوبت انجام نشد.");
            var a = await booking.BookAsync(
                new(r.ServiceId, r.SpecialistId, r.StartsAt, r.Name, r.Phone, r.Note), AppointmentSource.Online, ct);
            return Results.Created((string?)null, Receipt(a, await booking.CanCancelAsync(a, ct)));
        });

        // POST, not GET: a phone number does not belong in a URL or a server log.
        limited.MapPost("/find", async (MyBookingRequest r, BookingService booking, CancellationToken ct) =>
        {
            var a = await booking.FindForCustomerAsync(r.Code, r.Phone, ct);
            return Receipt(a, await booking.CanCancelAsync(a, ct));
        });

        limited.MapPost("/cancel", async (MyBookingRequest r, BookingService booking, CancellationToken ct) =>
        {
            var a = await booking.FindForCustomerAsync(r.Code, r.Phone, ct);
            await booking.CancelByCustomerAsync(a, ct);
            return Receipt(a, false);
        });
    }

    private static object Receipt(Appointment a, bool canCancel) => new
    {
        a.Code, a.CustomerName, Service = a.Service.Name, Specialist = a.Specialist.Name,
        a.StartsAt, a.EndsAt, a.PriceToman, a.Status, CanCancel = canCancel
    };
}
