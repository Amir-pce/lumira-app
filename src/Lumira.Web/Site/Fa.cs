using System.Globalization;

namespace Lumira.Web.Site;

/// <summary>Numbers, prices and dates the way a Persian reader expects them. js/lib.js does the same in the browser.</summary>
public static class Fa
{
    private static readonly PersianCalendar Calendar = new();
    private static readonly string[] Months =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];
    private static readonly string[] Days = ["یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه", "جمعه", "شنبه"];

    /// <summary>Saturday first.</summary>
    public static readonly DayOfWeek[] Week =
        [DayOfWeek.Saturday, DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    public static string Digits(object? value) =>
        string.Concat(Convert.ToString(value, CultureInfo.InvariantCulture)!.Select(c => char.IsAsciiDigit(c) ? (char)(c - '0' + '۰') : c));

    public static string Price(long toman) => Digits(toman.ToString("#,0", CultureInfo.InvariantCulture)).Replace(',', '٬') + " تومان";

    public static string Duration(int minutes)
    {
        var (hours, rest) = (minutes / 60, minutes % 60);
        return string.Join(" و ", new[] { hours > 0 ? $"{Digits(hours)} ساعت" : null, rest > 0 ? $"{Digits(rest)} دقیقه" : null }.OfType<string>());
    }

    public static string Weekday(DayOfWeek day) => Days[(int)day];
    public static string ShortDate(DateOnly day)
    {
        var at = day.ToDateTime(default);
        return $"{Digits(Calendar.GetDayOfMonth(at))} {Months[Calendar.GetMonth(at) - 1]}";
    }
    public static string LongDate(DateOnly day) => $"{Weekday(day.DayOfWeek)} {ShortDate(day)}";

    /// <summary>"امروز" and "فردا" when they fit, the weekday and date otherwise.</summary>
    public static string Near(DateOnly day, DateOnly today) =>
        day == today ? "امروز" : day == today.AddDays(1) ? "فردا" : LongDate(day);

    /// <summary>۹ for nine o'clock, ۹:۳۰ for half past.</summary>
    public static string Hour(TimeOnly time) => Digits(time.Minute == 0 ? time.Hour.ToString() : $"{time.Hour}:{time.Minute:00}");
}
