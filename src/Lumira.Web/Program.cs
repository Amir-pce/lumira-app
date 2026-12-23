using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Lumira.Web.Booking;
using Lumira.Web.Data;
using Lumira.Web.Endpoints;
using Lumira.Web.Site;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.WebEncoders;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

services.AddDbContext<AppDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
services.AddSingleton(TimeProvider.System);
services.AddSingleton<SalonClock>();
services.AddScoped<BookingService>();
services.AddScoped<SiteData>();
services.AddSingleton<PhotoStore>();
services.AddRazorPages();
services.AddRouting(o => o.LowercaseUrls = true);
// Without this every Persian letter leaves the server as &#x...; and the pages triple in size.
services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new(System.Text.Unicode.UnicodeRanges.All));
services.AddResponseCompression(o => { o.EnableForHttps = true; o.MimeTypes = [.. ResponseCompressionDefaults.MimeTypes, "image/svg+xml"]; });
// The keys that sign the panel's cookie. Many hosts keep them in memory only, and then every restart signs the salon out.
if (!builder.Environment.IsDevelopment())
    services.AddDataProtection().SetApplicationName("Lumira").PersistKeysToFileSystem(
        new(Path.GetFullPath(builder.Configuration["Keys:Folder"] ?? "App_Data/keys", builder.Environment.ContentRootPath)));
services.AddProblemDetails();
services.AddExceptionHandler<ErrorHandler>();
services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));

services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "lumira.admin";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict; // the panel's defence against forged cross-site requests
    o.ExpireTimeSpan = TimeSpan.FromHours(12);
    o.Events.OnValidatePrincipal = AdminEndpoints.CheckStillValidAsync;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
services.AddAuthorization();

services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (c, _) => await Results.Problem(
        detail: "تعداد درخواست‌ها زیاد بود. یک دقیقه صبر کنید و دوباره امتحان کنید.", statusCode: 429).ExecuteAsync(c.HttpContext);

    // Read per request, so tests can raise the limits through configuration.
    void PerAddress(string name, int fallback) => o.AddPolicy(name, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new()
        {
            PermitLimit = http.RequestServices.GetRequiredService<IConfiguration>().GetValue($"RateLimits:{name}", fallback),
            Window = TimeSpan.FromMinutes(1)
        }));
    PerAddress("booking", 12);
    PerAddress("login", 6);
});

var app = builder.Build();
await Seed.EnsureReadyAsync(app.Services, app.Configuration);

app.Use(async (http, next) =>
{
    // As the answer leaves, because a failed request has its headers cleared on the way.
    http.Response.OnStarting(() =>
    {
        var headers = http.Response.Headers;
        headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; frame-ancestors 'none'; base-uri 'self'";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        return Task.CompletedTask;
    });
    await next();
});
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseResponseCompression();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
        // Kept for a year only when a changed file also changes its address. The rest asks each time whether it is still current.
        c.File.Name.EndsWith(".woff2") || c.Context.Request.Query.ContainsKey("v") || c.Context.Request.Path.StartsWithSegments("/img/sample")
            ? "public,max-age=31536000" : "no-cache"
});
app.UseStaticFiles(new StaticFileOptions
{
    RequestPath = PhotoStore.Url,
    FileProvider = new PhysicalFileProvider(app.Services.GetRequiredService<PhotoStore>().Folder),
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "public,max-age=31536000,immutable" // names are never reused
});
// A mistyped address gets a page with a way out. The API keeps answering in JSON.
app.UseWhen(c => !c.Request.Path.StartsWithSegments("/api"), pages => pages.UseStatusCodePagesWithReExecute("/not-found"));
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapPublic();
app.MapAdmin();
app.MapRazorPages();
app.Run();

public partial class Program;
