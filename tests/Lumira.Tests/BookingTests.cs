using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Lumira.Tests;

/// <summary>Each test works on its own day, so they do not take each other's slots.</summary>
[Collection("salon")]
public class BookingTests(SalonApp app)
{
    private readonly HttpClient http = app.CreateClient();
    private static int phones;
    private static string NewPhone() => $"0912{Interlocked.Increment(ref phones):0000000}";

    private DateTime Day(int offset, int hour, int minute = 0) => app.Saturday.AddDays(offset).ToDateTime(new(hour, minute));

    private async Task<(int Service, int Specialist)> PickAsync(string service)
    {
        var salon = await http.GetAsync("/api/salon").Json();
        var id = salon.GetProperty("services").EnumerateArray().Single(s => s.Text("name") == service).GetProperty("id").GetInt32();
        var person = salon.GetProperty("team").EnumerateArray()
            .First(p => p.GetProperty("serviceIds").EnumerateArray().Any(x => x.GetInt32() == id)).GetProperty("id").GetInt32();
        return (id, person);
    }

    private Task<HttpResponseMessage> Book(int serviceId, int? specialistId, DateTime startsAt, string? phone = null, string? website = null) =>
        http.PostAsJsonAsync("/api/bookings", new { serviceId, specialistId, startsAt, name = "مشتری آزمایشی", phone = phone ?? NewPhone(), website });

    private async Task<List<string>> FreeTimes(int serviceId, int? specialistId, int dayOffset)
    {
        var date = app.Saturday.AddDays(dayOffset).ToString("yyyy-MM-dd");
        var days = await http.GetAsync($"/api/availability?serviceId={serviceId}{(specialistId is null ? "" : $"&specialistId={specialistId}")}").Json();
        return [.. days.EnumerateArray().Single(d => d.Text("date") == date).GetProperty("slots").EnumerateArray().Select(s => s.Text("time"))];
    }

    [Fact]
    public async Task Today_starts_after_the_notice_period_and_friday_is_closed()
    {
        var (service, person) = await PickAsync("میکاپ مجلسی");
        Assert.Equal("11:00", (await FreeTimes(service, person, 0))[0]);
        Assert.Empty(await FreeTimes(service, person, 6));
    }

    [Fact]
    public async Task Twenty_people_want_the_same_slot_and_exactly_one_gets_it()
    {
        var (service, person) = await PickAsync("ژلیش و طراحی ناخن");
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Book(service, person, Day(1, 10))));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(19, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Without_a_preference_two_people_get_two_specialists_and_the_third_gets_none()
    {
        var (service, _) = await PickAsync("لیفت و لمینت مژه");
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Book(service, null, Day(2, 10))));
        Assert.Equal(2, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.DoesNotContain("10:00", await FreeTimes(service, null, 2));
    }

    [Fact]
    public async Task Customer_books_finds_and_cancels_and_the_slot_opens_again()
    {
        var (service, person) = await PickAsync("میکاپ مجلسی");
        var phone = NewPhone();
        var booked = await Book(service, person, Day(4, 10), phone).Json(201);
        Assert.Equal("Pending", booked.Text("status"));
        Assert.DoesNotContain("10:00", await FreeTimes(service, person, 4));

        var code = booked.Text("code");
        await http.PostAsJsonAsync("/api/bookings/find", new { code, phone = NewPhone() }).Json(404);
        var found = await http.PostAsJsonAsync("/api/bookings/find", new { code = code.ToLower(), phone }).Json();
        Assert.True(found.GetProperty("canCancel").GetBoolean());

        await http.PostAsJsonAsync("/api/bookings/cancel", new { code, phone }).Json();
        Assert.Contains("10:00", await FreeTimes(service, person, 4));
    }

    [Fact]
    public async Task Booking_too_close_to_now_cannot_be_cancelled_online()
    {
        var (service, person) = await PickAsync("میکاپ مجلسی");
        var phone = NewPhone();
        var booked = await Book(service, person, Day(0, 16), phone).Json(201);
        await http.PostAsJsonAsync("/api/bookings/cancel", new { code = booked.Text("code"), phone }).Json(409);
    }

    [Theory]
    [InlineData(0, 9)]    // inside the notice period
    [InlineData(6, 10)]   // Friday
    [InlineData(2, 12)]   // would run into the lunch break
    [InlineData(-7, 10)]  // last week
    [InlineData(35, 10)]  // past the booking horizon
    public async Task Times_that_were_never_offered_are_refused(int day, int hour)
    {
        var (service, person) = await PickAsync("میکاپ مجلسی");
        await Book(service, person, Day(day, hour)).Json(409);
    }

    [Fact]
    public async Task Bad_input_and_bots_are_refused()
    {
        var (service, person) = await PickAsync("میکاپ مجلسی");
        await Book(service, person, Day(8, 10), phone: "123").Json(400);
        await Book(service, person, Day(8, 10), website: "http://spam").Json(400);
        await Book(9999, null, Day(8, 10)).Json(404);
        await http.PostAsync("/api/bookings", new StringContent("{oops", null, "application/json")).Json(400);
    }

    [Fact]
    public async Task One_phone_can_hold_three_open_bookings()
    {
        var (service, person) = await PickAsync("براشینگ");
        var phone = NewPhone();
        foreach (var hour in new[] { 10, 11, 12 }) await Book(service, person, Day(9, hour), phone).Json(201);
        await Book(service, person, Day(9, 15), phone).Json(409);
    }

    [Fact]
    public async Task Panel_is_closed_without_the_password()
    {
        await http.GetAsync("/api/admin/summary").Json(401);
        await http.GetAsync("/api/admin/day/2027-01-02").Json(401);
        await http.PutAsJsonAsync("/api/admin/settings", new { }).Json(401);
        await http.PostAsJsonAsync("/api/admin/login", new { password = "wrong" }).Json(401);
    }

    [Fact]
    public async Task Changing_the_password_signs_out_the_other_devices()
    {
        var mine = await app.AdminAsync();
        var other = await app.AdminAsync();
        await mine.PostAsJsonAsync("/api/admin/password", new { current = "wrong", next = "another-password" }).Json(400);
        await mine.PostAsJsonAsync("/api/admin/password", new { current = SalonApp.Password, next = "another-password" }).Json(204);
        await other.GetAsync("/api/admin/summary").Json(401);
        await mine.GetAsync("/api/admin/summary").Json();
        await mine.PostAsJsonAsync("/api/admin/password", new { current = "another-password", next = SalonApp.Password }).Json(204);
    }

    [Fact]
    public async Task Staff_confirm_move_and_cannot_double_book()
    {
        var admin = await app.AdminAsync();
        var (service, person) = await PickAsync("میکاپ مجلسی");
        var day = app.Saturday.AddDays(10).ToString("yyyy-MM-dd");
        await Book(service, person, Day(10, 9)).Json(201);
        async Task<JsonElement> Only(int hour) => (await admin.GetAsync($"/api/admin/day/{day}").Json()).GetProperty("appointments")
            .EnumerateArray().Single(a => a.GetProperty("startsAt").GetDateTime().Hour == hour);
        var id = (await Only(9)).GetProperty("id").GetInt32();

        await admin.PatchAsJsonAsync($"/api/admin/appointments/{id}", new { status = "Confirmed", staffNote = "تماس گرفته شد" }).Json(204);
        Assert.Equal("Confirmed", (await Only(9)).Text("status"));

        Task<HttpResponseMessage> Phone(int hour) => admin.PostAsJsonAsync("/api/admin/appointments",
            new { serviceId = service, specialistId = person, startsAt = Day(10, hour), name = "تلفنی", phone = NewPhone() });
        await Phone(9).Json(409);
        await Phone(20).Json(201); // staff may stay late
        await admin.PatchAsJsonAsync($"/api/admin/appointments/{id}", new { startsAt = Day(10, 20) }).Json(409);
        await admin.PatchAsJsonAsync($"/api/admin/appointments/{id}", new { startsAt = Day(10, 15) }).Json(204);
        Assert.Equal("تماس گرفته شد", (await Only(15)).Text("staffNote"));
    }

    [Fact]
    public async Task Cancelled_booking_cannot_come_back_onto_a_slot_someone_else_took()
    {
        var admin = await app.AdminAsync();
        var (service, person) = await PickAsync("فیشیال پوست");
        var day = app.Saturday.AddDays(11).ToString("yyyy-MM-dd");
        await Book(service, person, Day(11, 9)).Json(201);
        var id = (await admin.GetAsync($"/api/admin/day/{day}").Json()).GetProperty("appointments")[0].GetProperty("id").GetInt32();
        await admin.PatchAsJsonAsync($"/api/admin/appointments/{id}", new { status = "Cancelled" }).Json(204);
        await Book(service, person, Day(11, 9)).Json(201);
        await admin.PatchAsJsonAsync($"/api/admin/appointments/{id}", new { status = "Confirmed" }).Json(409);
        var rows = (await admin.GetAsync($"/api/admin/day/{day}").Json()).GetProperty("appointments").EnumerateArray().ToList();
        Assert.Equal("Cancelled", rows.Single(a => a.GetProperty("id").GetInt32() == id).Text("status"));
    }

    [Fact]
    public async Task Closing_the_salon_empties_the_day_and_counts_who_to_call()
    {
        var admin = await app.AdminAsync();
        var (service, person) = await PickAsync("میکاپ مجلسی");
        await Book(service, person, Day(16, 10)).Json(201);
        var made = await admin.PostAsJsonAsync("/api/admin/closures", new { startsAt = Day(16, 0), endsAt = Day(17, 0), reason = "تعطیل رسمی" }).Json(201);
        Assert.Equal(1, made.GetProperty("affected").GetInt32());
        Assert.Empty(await FreeTimes(service, null, 16));
        Assert.NotEmpty(await FreeTimes(service, null, 17));
    }

    [Fact]
    public async Task Price_change_does_not_touch_a_booking_already_made()
    {
        var admin = await app.AdminAsync();
        var made = await admin.PostAsJsonAsync("/api/admin/services",
            new { name = "اصلاح ابرو", category = "صورت", durationMinutes = 30, priceToman = 200_000, sortOrder = 9, isActive = true }).Json(201);
        var id = made.GetProperty("id").GetInt32();
        var hours = new[] { new { day = (int)Day(18, 0).DayOfWeek, start = "10:00", end = "12:00" } };
        await admin.PostAsJsonAsync("/api/admin/specialists", new { name = "لیلا", title = "ابرو", sortOrder = 9, isActive = true, serviceIds = new[] { id }, hours }).Json(201);

        Assert.Equal(["10:00", "10:30", "11:00", "11:30"], await FreeTimes(id, null, 18));
        var phone = NewPhone();
        var booked = await Book(id, null, Day(18, 10), phone).Json(201);
        await admin.PutAsJsonAsync($"/api/admin/services/{id}",
            new { name = "اصلاح ابرو", category = "صورت", durationMinutes = 30, priceToman = 350_000, sortOrder = 9, isActive = false }).Json(204);
        var found = await http.PostAsJsonAsync("/api/bookings/find", new { code = booked.Text("code"), phone }).Json();
        Assert.Equal(200_000, found.GetProperty("priceToman").GetInt64());
        await Book(id, null, Day(18, 11)).Json(404);
    }

    [Fact]
    public async Task Working_hours_that_overlap_are_refused()
    {
        var admin = await app.AdminAsync();
        var hours = new[] { new { day = 6, start = "09:00", end = "13:00" }, new { day = 6, start = "12:00", end = "17:00" } };
        await admin.PostAsJsonAsync("/api/admin/specialists", new { name = "الف", title = "ب", sortOrder = 1, isActive = true, serviceIds = Array.Empty<int>(), hours }).Json(400);
    }

    [Fact]
    public async Task A_panel_left_open_cannot_revive_what_the_customer_cancelled()
    {
        var admin = await app.AdminAsync();
        var (service, person) = await PickAsync("براشینگ");
        var phone = NewPhone();
        var code = (await Book(service, person, Day(14, 11), phone).Json(201)).Text("code");
        var id = (await admin.PostAsJsonAsync("/api/admin/search", new { query = code }).Json())[0].GetProperty("id").GetInt32();
        await http.PostAsJsonAsync("/api/bookings/cancel", new { code, phone }).Json();

        await admin.PatchAsJsonAsync($"/api/admin/appointments/{id}", new { status = "Confirmed", seen = "Pending" }).Json(409);
        Assert.Equal("Cancelled", (await http.PostAsJsonAsync("/api/bookings/find", new { code, phone }).Json()).Text("status"));
        await admin.PatchAsJsonAsync($"/api/admin/appointments/{id}", new { status = "Confirmed", seen = "Cancelled" }).Json(204);
    }

    [Fact]
    public async Task Names_and_numbers_are_found_however_they_are_typed()
    {
        var admin = await app.AdminAsync();
        var (service, person) = await PickAsync("براشینگ");
        await admin.PostAsJsonAsync("/api/admin/appointments", new { serviceId = service, specialistId = person, startsAt = Day(14, 14), name = "زهرا كريمي", phone = "09351112233" }).Json(201);
        foreach (var query in new[] { "کریمی", "كريمي", "+98 935 111 2233", "0935-111-2233", "۰۹۳۵۱۱۱۲۲۳۳" })
            Assert.Single((await admin.PostAsJsonAsync("/api/admin/search", new { query }).Json()).EnumerateArray());
    }

    [Fact]
    public async Task A_booking_that_runs_past_midnight_sees_the_next_day()
    {
        var admin = await app.AdminAsync();
        var (service, person) = await PickAsync("بالیاژ و رنگ مو");
        Task<HttpResponseMessage> Staff(DateTime at) => admin.PostAsJsonAsync("/api/admin/appointments", new { serviceId = service, specialistId = person, startsAt = at, name = "آخر شب", phone = NewPhone() });
        await Staff(Day(13, 0, 30)).Json(201);
        await Staff(Day(12, 22, 30)).Json(409);
        await Staff(Day(12, 21, 30)).Json(201);
    }

    [Fact]
    public async Task Asking_for_many_days_at_once_does_not_pass_the_limit_of_one_phone()
    {
        var (service, person) = await PickAsync("فیشیال پوست");
        var phone = NewPhone();
        int[] days = [0, 1, 2, 4, 5, 7, 8, 9]; // not the day off, not Friday
        var results = await Task.WhenAll(days.Select(d => Book(service, person, Day(d, 11), phone)));
        Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.DoesNotContain(results, r => r.StatusCode == HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Nonsense_is_refused_without_breaking_anything()
    {
        var admin = await app.AdminAsync();
        var (service, person) = await PickAsync("براشینگ");
        await Book(service, person, DateTime.MaxValue.AddMinutes(-1)).Json(400);
        await admin.PostAsJsonAsync("/api/admin/closures", new { specialistId = 9999, startsAt = Day(1, 0), endsAt = Day(2, 0) }).Json(404);
        await admin.PostAsJsonAsync("/api/admin/appointments", new { serviceId = service, specialistId = person, startsAt = Day(12, 11), name = "وضعیت", phone = NewPhone() }).Json(201);
        var id = (await admin.PostAsJsonAsync("/api/admin/search", new { query = "وضعیت" }).Json())[0].GetProperty("id").GetInt32();
        await admin.PatchAsJsonAsync($"/api/admin/appointments/{id}", new { status = 99 }).Json(400);

        var settings = (await admin.GetAsync("/api/admin/settings").Json()).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value);
        await admin.PutAsJsonAsync("/api/admin/settings", new Dictionary<string, object?>(settings) { ["phone"] = "ندارم" }).Json(400);
        await admin.PutAsJsonAsync("/api/admin/settings", new Dictionary<string, object?>(settings) { ["instagram"] = "https://instagram.com/lumira.salon/?hl=fa" }).Json(204);
        Assert.Contains("https://instagram.com/lumira.salon\"", await http.GetStringAsync("/contact"));
        await admin.PutAsJsonAsync("/api/admin/settings", settings).Json(204);
    }
}
