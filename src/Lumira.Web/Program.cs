using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Lumira.Web.Booking;
using Lumira.Web.Data;
using Lumira.Web.Endpoints;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

services.AddDbContext<AppDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
services.AddSingleton(TimeProvider.System);
services.AddSingleton<SalonClock>();
services.AddScoped<BookingService>();
services.AddProblemDetails();
services.AddExceptionHandler<ErrorHandler>();
services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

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

app.UseExceptionHandler();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.Use(async (http, next) =>
{
    var headers = http.Response.Headers;
    headers.ContentSecurityPolicy = "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'self'";
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "same-origin";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
        c.File.Name.EndsWith(".woff2") ? "public,max-age=31536000" : "no-cache"
});
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapPublic();
app.MapAdmin();
app.Run();

public partial class Program;
