using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Lumira.Web.Data;

/// <summary>Creates the database and, the first time only, a sample salon to edit from the panel.</summary>
public static class Seed
{
    public static async Task EnsureReadyAsync(IServiceProvider services, IConfiguration config)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        // Samples go in once, together with the table. A salon that deletes them does not get them back.
        var addSamples = (await db.Database.GetPendingMigrationsAsync()).Any(m => m.EndsWith("_Photos"));
        await db.Database.MigrateAsync();
        if (!await db.Salons.AnyAsync()) await AddSalonAsync(db, config);
        if (addSamples)
        {
            db.Photos.AddRange(SamplePhotos.For(await db.Services.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync()));
            await db.SaveChangesAsync();
        }
    }

    private static async Task AddSalonAsync(AppDb db, IConfiguration config)
    {

        var password = config["Admin:Password"];
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
            throw new InvalidOperationException(
                "First run needs an admin password of at least 8 characters. Set Admin__Password (environment) or Admin:Password (user-secrets).");

        var salon = new Salon
        {
            Name = "لومیرا",
            LatinName = "Lumira",
            Phone = "02100000000",
            Address = "نشانی سالن را از پنل، بخش تنظیمات وارد کنید"
        };
        salon.AdminPasswordHash = new PasswordHasher<Salon>().HashPassword(salon, password);
        db.Salons.Add(salon);

        static Service S(string name, string category, int minutes, long price, int order, string description) => new()
        {
            Name = name, Category = category, DurationMinutes = minutes, PriceToman = price, SortOrder = order, Description = description
        };
        var bridal = S("میکاپ عروس", "میکاپ", 150, 3_900_000, 1, "زیرسازی پوست، میکاپ و مژه. یک جلسه تست هم دارد.");
        var makeup = S("میکاپ مجلسی", "میکاپ", 75, 1_900_000, 2, "میکاپ سبک و ماندگار برای مهمانی و عکاسی.");
        var lash = S("لیفت و لمینت مژه", "میکاپ", 60, 890_000, 3, "فرم طبیعی مژه‌های خودتان، بدون کاشت.");
        var color = S("بالیاژ و رنگ مو", "مو", 180, 2_800_000, 4, "مشاوره‌ی رنگ، بالیاژ و ماسک بعد از رنگ.");
        var blow = S("براشینگ", "مو", 45, 650_000, 5, "شست‌وشو و حالت‌دهی.");
        var nails = S("ژلیش و طراحی ناخن", "ناخن", 90, 750_000, 6, "مانیکور، ژلیش و طرح ساده.");
        var facial = S("فیشیال پوست", "پوست", 75, 1_100_000, 7, "پاک‌سازی، آبرسانی و ماساژ صورت.");

        // Saturday to Thursday with a lunch break; Thursday closes early.
        static List<WorkingHours> Week(int open, int close, params DayOfWeek[] off)
        {
            var hours = new List<WorkingHours>();
            foreach (var day in Enum.GetValues<DayOfWeek>())
            {
                if (day == DayOfWeek.Friday || off.Contains(day)) continue;
                hours.Add(new() { Day = day, Start = new(open, 0), End = new(13, 0) });
                if (day != DayOfWeek.Thursday) hours.Add(new() { Day = day, Start = new(14, 0), End = new(close, 0) });
            }
            return hours;
        }
        db.Specialists.AddRange(
            new() { Name = "رها نیک‌فر", Title = "میکاپ عروس و مجلسی", SortOrder = 1, Services = [bridal, makeup, lash], Hours = Week(9, 18) },
            new() { Name = "مینا اردلان", Title = "رنگ و لایت", SortOrder = 2, Services = [color, blow], Hours = Week(10, 19, DayOfWeek.Sunday) },
            new() { Name = "سارا کیانی", Title = "ناخن", SortOrder = 3, Services = [nails], Hours = Week(10, 19) },
            new() { Name = "نیکا مهر", Title = "پوست و مژه", SortOrder = 4, Services = [facial, lash], Hours = Week(9, 17, DayOfWeek.Tuesday) });
        await db.SaveChangesAsync();
    }
}
