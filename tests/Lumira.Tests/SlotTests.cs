using Lumira.Web.Booking;

namespace Lumira.Tests;

public class SlotTests
{
    private static readonly DateOnly Day = new(2027, 1, 2);
    private static readonly (TimeOnly, TimeOnly)[] Hours = [(new(9, 0), new(13, 0)), (new(14, 0), new(17, 0))];
    private static DateTime At(int hour, int minute = 0) => Day.ToDateTime(new(hour, minute));

    private static List<string> Free(int duration, Span[]? taken = null, DateTime? earliest = null) =>
        [.. Slots.Free(Day, duration, 30, Hours, taken ?? [], earliest ?? At(0)).Select(t => t.ToString("HH:mm"))];

    [Fact]
    public void Service_must_finish_before_the_break_and_before_closing()
    {
        var free = Free(90);
        Assert.Contains("11:30", free);
        Assert.DoesNotContain("12:00", free);
        Assert.Equal("15:30", free[^1]);
    }

    [Fact]
    public void Booked_time_is_not_offered_but_the_minute_it_ends_is()
    {
        var free = Free(60, [new(At(10), At(11))]);
        Assert.Contains("09:00", free);
        Assert.DoesNotContain("09:30", free);
        Assert.DoesNotContain("10:30", free);
        Assert.Contains("11:00", free);
    }

    [Fact]
    public void Nothing_is_offered_before_the_earliest_allowed_time() =>
        Assert.Equal("14:30", Free(60, earliest: At(14, 10))[0]);

    [Fact]
    public void Service_longer_than_every_stretch_has_no_slot() => Assert.Empty(Free(300));

    [Theory]
    [InlineData("09123456789", "09123456789")]
    [InlineData("۰۹۱۲۳۴۵۶۷۸۹", "09123456789")]
    [InlineData("٠٩١٢ ٣٤٥ ٦٧٨٩", "09123456789")]
    [InlineData("+98 912 345 6789", "09123456789")]
    [InlineData("00989123456789", "09123456789")]
    [InlineData("9123456789", "09123456789")]
    [InlineData("02188776655", null)]
    [InlineData("0912345", null)]
    [InlineData(null, null)]
    public void Phone_numbers_are_read_the_way_people_type_them(string? typed, string? expected) =>
        Assert.Equal(expected, Phone.Normalise(typed));
}
