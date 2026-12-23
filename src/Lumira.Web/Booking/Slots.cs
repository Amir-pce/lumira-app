namespace Lumira.Web.Booking;

public readonly record struct Span(DateTime Start, DateTime End)
{
    /// <summary>Touching is not overlapping: one appointment may start the minute another ends.</summary>
    public bool Overlaps(Span other) => Start < other.End && other.Start < End;
}

public static class Slots
{
    /// <summary>
    /// Start times on which the whole service fits: inside one working stretch, clear of
    /// everything already taken, and not before <paramref name="earliest"/>.
    /// </summary>
    public static List<TimeOnly> Free(
        DateOnly day, int durationMinutes, int stepMinutes,
        IEnumerable<(TimeOnly Start, TimeOnly End)> hours,
        IReadOnlyCollection<Span> taken, DateTime earliest)
    {
        var free = new List<TimeOnly>();
        foreach (var (start, end) in hours.OrderBy(h => h.Start))
        {
            var closes = day.ToDateTime(end);
            for (var at = day.ToDateTime(start); at.AddMinutes(durationMinutes) <= closes; at = at.AddMinutes(stepMinutes))
            {
                var slot = new Span(at, at.AddMinutes(durationMinutes));
                if (at >= earliest && !taken.Any(slot.Overlaps)) free.Add(TimeOnly.FromDateTime(at));
            }
        }
        return free;
    }
}
