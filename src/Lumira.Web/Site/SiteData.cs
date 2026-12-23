using System.Text.Json;
using Lumira.Web.Booking;
using Lumira.Web.Data;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Lumira.Web.Site;

/// <summary>What every public page needs: the salon, its bookable services, its team and its pictures.</summary>
public class SiteData(AppDb db, SalonClock clock)
{
    public Salon Salon { get; private set; } = null!;
    public List<Service> Services { get; private set; } = [];
    public List<Specialist> Team { get; private set; } = [];
    public List<Photo> Photos { get; private set; } = [];
    public DateOnly Today => clock.Today;
    public bool IsOver => OpenToday is { } o && TimeOnly.FromDateTime(clock.Now) >= o.Close;

    /// <summary>Today's hours with holidays and leave taken out, or null when nobody is in.</summary>
    public (TimeOnly Open, TimeOnly Close)? OpenToday { get; private set; }

    /// <summary>"سالن زیبایی لومیرا", unless the salon's own name already says what it is.</summary>
    public string Title => TitleWords.Any(w => Salon.Name.StartsWith(w)) ? Salon.Name : $"سالن زیبایی {Salon.Name}";
    private static readonly string[] TitleWords = ["سالن", "آرایشگاه", "مرکز", "کلینیک", "استودیو", "مجموعه"];

    /// <summary>The number as a phone dials it.</summary>
    public string Dial => string.Concat(Salon.Phone.Where(c => char.IsAsciiDigit(c) || c == '+'));

    public async Task LoadAsync(CancellationToken ct)
    {
        Salon = await db.Salons.AsNoTracking().SingleAsync(ct);
        Services = await db.Services.AsNoTracking().Where(s => s.IsActive && s.Specialists.Any(p => p.IsActive))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync(ct);
        Team = await db.Specialists.AsNoTracking().Include(p => p.Hours).Include(p => p.Services).AsSplitQuery()
            .Where(p => p.IsActive).OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync(ct);
        Photos = await db.Photos.AsNoTracking().Where(p => p.IsVisible).OrderBy(p => p.SortOrder).ThenByDescending(p => p.Id).ToListAsync(ct);
        var (from, to) = (Today.ToDateTime(default), Today.AddDays(1).ToDateTime(default));
        OpenToday = Remaining(await db.Closures.AsNoTracking().Where(c => c.StartsAt < to && c.EndsAt > from).OrderBy(c => c.StartsAt).ToListAsync(ct));
        foreach (var photo in Photos) photo.Service = Services.Find(s => s.Id == photo.ServiceId);
    }

    public IEnumerable<string> Categories => Services.Select(s => s.Category).Distinct();
    public List<Photo> Gallery => [.. Photos.Where(p => p.Place == PhotoPlace.Gallery)];
    public Photo? At(PhotoPlace place) => Photos.Find(p => p.Place == place);
    public Photo? Of(Specialist person) => Photos.Find(p => p.Place == PhotoPlace.Team && p.SpecialistId == person.Id);

    /// <summary>From the first person in to the last person out, or null on a day nobody works.</summary>
    public (TimeOnly Open, TimeOnly Close)? OpenOn(DayOfWeek day)
    {
        var hours = Team.SelectMany(p => p.Hours).Where(h => h.Day == day).ToList();
        return hours.Count == 0 ? null : (hours.Min(h => h.Start), hours.Max(h => h.End));
    }

    private (TimeOnly, TimeOnly)? Remaining(List<Closure> closures)
    {
        var spans = new List<(DateTime Start, DateTime End)>();
        foreach (var person in Team)
            foreach (var h in person.Hours.Where(h => h.Day == Today.DayOfWeek))
            {
                var (start, end) = (Today.ToDateTime(h.Start), Today.ToDateTime(h.End));
                foreach (var c in closures.Where(c => c.SpecialistId is null || c.SpecialistId == person.Id))
                {
                    if (c.StartsAt <= start && c.EndsAt > start) start = c.EndsAt;
                    if (c.EndsAt >= end && c.StartsAt < end) end = c.StartsAt;
                }
                if (start < end) spans.Add((start, end));
            }
        return spans.Count == 0 ? null : (TimeOnly.FromDateTime(spans.Min(s => s.Start)), TimeOnly.FromDateTime(spans.Max(s => s.End)));
    }

    public string? WhatsAppLink => Salon.WhatsApp is { Length: 11 } n ? $"https://wa.me/98{n[1..]}" : null;
    public string? InstagramLink => Salon.Instagram is { } id ? $"https://instagram.com/{Uri.EscapeDataString(id)}" : null;

    /// <summary>The salon as search engines read it.</summary>
    public string JsonLd(string origin) => JsonSerializer.Serialize(new Dictionary<string, object?>
    {
        ["@context"] = "https://schema.org",
        ["@type"] = "BeautySalon",
        ["name"] = Salon.Name,
        ["url"] = origin,
        ["telephone"] = Dial,
        ["address"] = Salon.Address,
        ["image"] = At(PhotoPlace.Hero) is { } hero ? origin + hero.Large : null,
        ["openingHoursSpecification"] = Fa.Week.Where(d => OpenOn(d) is not null).Select(d => new Dictionary<string, object?>
        {
            ["@type"] = "OpeningHoursSpecification",
            ["dayOfWeek"] = d.ToString(),
            ["opens"] = OpenOn(d)!.Value.Open.ToString("HH:mm"),
            ["closes"] = OpenOn(d)!.Value.Close.ToString("HH:mm")
        }),
        ["makesOffer"] = Services.Select(s => new Dictionary<string, object?>
        {
            ["@type"] = "Offer", ["name"] = s.Name, ["description"] = s.Description,
            ["price"] = s.PriceToman * 10, ["priceCurrency"] = "IRR"
        })
    });
}

/// <summary>Base of the public pages: loads the salon before anything is drawn.</summary>
public class SitePage(SiteData site) : PageModel
{
    public SiteData Site { get; } = site;

    public override async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        await Site.LoadAsync(context.HttpContext.RequestAborted);
        await next();
    }
}
