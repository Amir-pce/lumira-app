using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Lumira.Tests;

/// <summary>The pages a visitor or a search engine gets without any script, and the pictures on them.</summary>
[Collection("salon")]
public class SiteTests(SalonApp app)
{
    private readonly HttpClient http = app.CreateClient();
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[60]];

    private static MultipartFormDataContent Upload(byte[] large, string title, byte[]? small = null) => new()
    {
        { new ByteArrayContent(large), "large", "large.jpg" },
        { new ByteArrayContent(small ?? Jpeg), "small", "small.jpg" },
        { new StringContent("1200"), "width" }, { new StringContent("1500"), "height" },
        { new StringContent("Gallery"), "place" }, { new StringContent(title), "title" }
    };

    [Theory]
    [InlineData("/", "۳٬۹۰۰٬۰۰۰ تومان")]
    [InlineData("/services", "۲٬۸۰۰٬۰۰۰ تومان")]
    [InlineData("/gallery", "/booking?service=")]
    [InlineData("/booking", "کِی وقت دارید؟")]
    [InlineData("/about", "۹ تا ۱۳ و ۱۴ تا ۱۸")]
    [InlineData("/contact", "پنجشنبه")]
    [InlineData("/my-booking", "کد پیگیری")]
    public async Task Every_page_carries_its_content_and_one_title(string path, string content)
    {
        var html = await http.GetStringAsync(path);
        Assert.Contains(content, html);
        Assert.Single(html.Split("<h1").Skip(1));
        Assert.Contains("<html lang=\"fa\" dir=\"rtl\">", html);
    }

    [Fact]
    public async Task Home_page_offers_hours_that_really_are_free()
    {
        var html = WebUtility.HtmlDecode(await http.GetStringAsync("/"));
        var links = System.Text.RegularExpressions.Regex.Matches(html, @"/booking\?service=(\d+)&at=([\d-]+)T([\d:]{5})");
        Assert.NotEmpty(links);
        foreach (var link in links.DistinctBy(l => l.Value))
        {
            var days = await http.GetAsync($"/api/availability?serviceId={link.Groups[1].Value}").Json();
            var day = days.EnumerateArray().Single(d => d.Text("date") == link.Groups[2].Value);
            Assert.Contains(link.Groups[3].Value, day.GetProperty("slots").EnumerateArray().Select(s => s.Text("time")));
        }
    }

    [Fact]
    public async Task Wrong_address_gets_a_page_with_a_way_back_and_the_api_keeps_answering_json()
    {
        var page = await http.GetAsync("/nothing-here");
        Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
        Assert.Contains("href=\"/booking\"", await page.Content.ReadAsStringAsync());
        var api = await http.GetAsync("/api/nothing-here");
        Assert.Equal(HttpStatusCode.NotFound, api.StatusCode);
        Assert.DoesNotContain("<html", await api.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Uploaded_photo_appears_can_be_hidden_and_its_files_go_when_it_is_deleted()
    {
        var admin = await app.AdminAsync();
        var id = (await admin.PostAsync("/api/admin/photos", Upload(Jpeg, "بافت آزمایشی")).Json(201)).GetProperty("id").GetInt32();
        Assert.Contains("بافت آزمایشی", await http.GetStringAsync("/gallery"));

        var listed = (await admin.GetAsync("/api/admin/photos").Json()).EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id);
        Assert.Equal("image/jpeg", (await http.GetAsync(listed.Text("url"))).Content.Headers.ContentType!.MediaType);
        Assert.Equal(2, Directory.GetFiles(app.Photos).Length);

        await admin.PutAsJsonAsync($"/api/admin/photos/{id}", new { place = "Gallery", title = "بافت آزمایشی", sortOrder = 0, isVisible = false }).Json(204);
        Assert.DoesNotContain("بافت آزمایشی", await http.GetStringAsync("/gallery"));

        await admin.DeleteAsync($"/api/admin/photos/{id}").Json(204);
        Assert.Empty(Directory.GetFiles(app.Photos));
    }

    [Fact]
    public async Task A_page_named_like_a_photo_is_refused_and_nothing_is_kept()
    {
        var admin = await app.AdminAsync();
        await admin.PostAsync("/api/admin/photos", Upload("<html><script>alert(1)</script></html>"u8.ToArray(), "جعلی")).Json(400);
        await admin.PostAsync("/api/admin/photos", Upload(Jpeg, "جعلی", "GIF89a, not a photo"u8.ToArray())).Json(400);
        await admin.PostAsync("/api/admin/photos", Upload(Jpeg, "")).Json(400);
        Assert.Empty(Directory.GetFiles(app.Photos));
    }

    [Fact]
    public async Task Photos_cannot_be_touched_without_signing_in()
    {
        await http.GetAsync("/api/admin/photos").Json(401);
        await http.PostAsync("/api/admin/photos", Upload(Jpeg, "ناشناس")).Json(401);
        await http.DeleteAsync("/api/admin/photos/1").Json(401);
    }

    [Fact]
    public async Task What_the_salon_writes_is_shown_as_text_and_only_a_web_address_becomes_the_map_link()
    {
        var admin = await app.AdminAsync();
        var before = await admin.GetAsync("/api/admin/settings").Json();
        Dictionary<string, object?> With(string? whatsApp, string? mapUrl, string? about)
        {
            var body = before.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value);
            (body["whatsApp"], body["mapUrl"], body["about"]) = (whatsApp, mapUrl, about);
            return body;
        }

        await admin.PutAsJsonAsync("/api/admin/settings", With(null, "javascript:alert(1)", null)).Json(400);
        await admin.PutAsJsonAsync("/api/admin/settings", With("۰۹۱۲۱۲۳۴۵۶۷", "https://neshan.org/maps/x", "سالن ما <script>alert(1)</script>")).Json(204);
        var contact = await http.GetStringAsync("/contact");
        Assert.Contains("https://wa.me/989121234567", contact);
        Assert.Contains("https://neshan.org/maps/x", contact);
        Assert.DoesNotContain("<script>alert(1)", await http.GetStringAsync("/about"));
        var renamed = With(null, null, null);
        renamed["latinName"] = "Rose & Co";
        await admin.PutAsJsonAsync("/api/admin/settings", renamed).Json(204);
        Assert.Contains("Rose &amp; Co", await http.GetStringAsync("/"));
        renamed["latinName"] = "رز";
        await admin.PutAsJsonAsync("/api/admin/settings", renamed).Json(400);
        renamed["latinName"] = null; // the Persian name takes its place
        await admin.PutAsJsonAsync("/api/admin/settings", renamed).Json(204);
        Assert.DoesNotContain("Rose", await http.GetStringAsync("/"));
        await admin.PutAsJsonAsync("/api/admin/settings", before).Json(204);
    }

    [Fact]
    public async Task A_day_closed_from_the_panel_is_closed_on_the_site_too()
    {
        var admin = await app.AdminAsync();
        Assert.Contains("منتظر شما هستیم", await http.GetStringAsync("/"));
        await admin.PostAsJsonAsync("/api/admin/closures", new { startsAt = app.Saturday.ToDateTime(default), endsAt = app.Saturday.AddDays(1).ToDateTime(default) }).Json(201);
        var id = (await admin.GetAsync("/api/admin/closures").Json()).EnumerateArray().Single(c => c.Text("startsAt").StartsWith(app.Saturday.ToString("yyyy-MM-dd"))).GetProperty("id").GetInt32();
        var home = await http.GetStringAsync("/");
        Assert.Contains("امروز تعطیل", home);
        Assert.DoesNotContain("منتظر شما هستیم", home);
        await admin.DeleteAsync($"/api/admin/closures/{id}").Json(204);
    }

    [Fact]
    public async Task Pages_travel_compressed_and_only_addresses_that_change_are_kept()
    {
        var ask = new HttpRequestMessage(HttpMethod.Get, "/") { Headers = { { "Accept-Encoding", "br" } } };
        Assert.Equal(["br"], (await http.SendAsync(ask)).Content.Headers.ContentEncoding);
        Assert.True((await http.GetAsync("/img/icons.svg")).Headers.CacheControl!.NoCache);
        Assert.Equal(TimeSpan.FromDays(365), (await http.GetAsync("/img/icons.svg?v=1")).Headers.CacheControl!.MaxAge);
        Assert.Contains("/img/icons.svg?v=", await http.GetStringAsync("/"));
    }
}
