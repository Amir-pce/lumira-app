using System.Net.Http.Json;
using System.Text.Json;
using Lumira.Web.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lumira.Tests;

/// <summary>
/// The real application on a real SQL Server database of its own (LumiraTest), with the clock
/// stopped at nine in the morning, Tehran time, on a coming Saturday.
/// </summary>
public class SalonApp : WebApplicationFactory<Program>
{
    public const string Password = "test-password";
    private const string Database = "LumiraTest";
    private static readonly string Connection =
        Environment.GetEnvironmentVariable("LUMIRA_TEST_DB")
        ?? $"Server=localhost;Database={Database};Trusted_Connection=True;TrustServerCertificate=True";

    public DateOnly Saturday { get; }
    public string Photos { get; } = Directory.CreateTempSubdirectory("lumira-photos-").FullName;
    private readonly StoppedClock clock;

    public SalonApp()
    {
        if (!new SqlConnectionStringBuilder(Connection).InitialCatalog.EndsWith("Test"))
            throw new InvalidOperationException("Tests delete their database first, so its name has to end in 'Test'.");
        using var db = new AppDb(new DbContextOptionsBuilder<AppDb>().UseSqlServer(Connection).Options);
        db.Database.EnsureDeleted();

        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2);
        while (day.DayOfWeek != DayOfWeek.Saturday) day = day.AddDays(1);
        Saturday = day;
        clock = new(new(day.ToDateTime(new(9, 0)), TimeSpan.FromHours(3.5)));
    }

    protected override void ConfigureWebHost(IWebHostBuilder web)
    {
        web.UseSetting("ConnectionStrings:Default", Connection);
        web.UseSetting("Admin:Password", Password);
        web.UseSetting("Photos:Folder", Photos);
        web.UseSetting("RateLimits:booking", "10000");
        web.UseSetting("RateLimits:login", "10000");
        web.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock));
    }

    public async Task<HttpClient> AdminAsync()
    {
        var client = CreateClient(new() { BaseAddress = new("https://localhost") });
        (await client.PostAsJsonAsync("/api/admin/login", new { password = Password })).EnsureSuccessStatusCode();
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(Photos)) Directory.Delete(Photos, recursive: true);
    }

    private class StoppedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
    }
}

/// <summary>There is one test database, so the classes that use it share one application and take turns.</summary>
[CollectionDefinition("salon")]
public class SalonCollection : ICollectionFixture<SalonApp>;

public static class Http
{
    public static async Task<JsonElement> Json(this Task<HttpResponseMessage> sending, int expected = 200)
    {
        var response = await sending;
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == expected, $"Expected {expected}, got {(int)response.StatusCode}: {body}");
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement;
    }

    public static string Text(this JsonElement e, string name) => e.GetProperty(name).GetString()!;
}
