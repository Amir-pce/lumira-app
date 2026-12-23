using Lumira.Web.Booking;
using Lumira.Web.Data;
using Lumira.Web.Site;

namespace Lumira.Web.Pages;

public class IndexModel(SiteData site, BookingService booking) : SitePage(site)
{
    private const int DaysShown = 3, TimesShown = 4;

    /// <summary>The next days with an opening for the first service that has one; js/home.js does the same for the others.</summary>
    public List<FreeDay> Openings { get; private set; } = [];
    public Service? Shown { get; private set; }
    public Dictionary<int, NextFree> Next { get; private set; } = [];
    public Service? Bridal { get; private set; }
    public FreeDay? BridalDay { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Bridal = Site.Services.Find(s => s.Name.Contains("عروس"));
        foreach (var service in Site.Services)
        {
            var open = (await booking.FindFreeAsync(service.Id, null, ct)).Where(d => d.Slots.Count > 0).ToList();
            if (service.Id == Bridal?.Id) BridalDay = open.FirstOrDefault();
            if (Shown is null && open.Count > 0)
            {
                Shown = service;
                Openings = [.. open.Take(DaysShown).Select(d => d with { Slots = Spread(d.Slots) })];
            }
            if (Shown is not null && (Bridal is null || service.Id == Bridal.Id || BridalDay is not null)) break;
        }
        Next = await booking.NextPerPersonAsync(Site.Team, Site.Salon, ct);
    }

    /// <summary>A few times across the whole day say more than the first four of the morning.</summary>
    private static List<FreeSlot> Spread(List<FreeSlot> slots) => slots.Count <= TimesShown ? slots
        : [.. Enumerable.Range(0, TimesShown).Select(i => slots[i * (slots.Count - 1) / (TimesShown - 1)])];

    public static string BookLink(int service, DateOnly date, string time) => $"/booking?service={service}&at={date:yyyy-MM-dd}T{time}";
}
