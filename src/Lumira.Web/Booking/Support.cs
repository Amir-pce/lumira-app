using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics;

namespace Lumira.Web.Booking;

public static partial class Phone
{
    [GeneratedRegex(@"^09\d{9}$")]
    private static partial Regex Mobile();

    /// <summary>
    /// Accepts what people really type (Persian or Arabic digits, spaces, +98) and returns
    /// 09xxxxxxxxx, or null when it is not an Iranian mobile number.
    /// </summary>
    public static string? Normalise(string? input)
    {
        var digits = new string(LatinDigits(input).Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("0098")) digits = "0" + digits[4..];
        else if (digits.StartsWith("98") && digits.Length == 12) digits = "0" + digits[2..];
        else if (digits.StartsWith('9') && digits.Length == 10) digits = "0" + digits;
        return Mobile().IsMatch(digits) ? digits : null;
    }

    public static string LatinDigits(string? input)
    {
        var result = new StringBuilder();
        foreach (var c in input ?? "")
            result.Append(c switch
            {
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (c - '\u06F0')), // Persian
                >= '\u0660' and <= '\u0669' => (char)('0' + (c - '\u0660')), // Arabic
                _ => c
            });
        return result.ToString();
    }
}

/// <summary>"Now" at the salon, wherever the server happens to be hosted.</summary>
public class SalonClock(TimeProvider time)
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
    public DateTime Now => TimeZoneInfo.ConvertTime(time.GetUtcNow(), Tehran).DateTime;
    public DateOnly Today => DateOnly.FromDateTime(Now);
}

/// <summary>Something the person can act on. The message is shown to them as it is.</summary>
public class UserError(string message, int status = StatusCodes.Status400BadRequest) : Exception(message)
{
    public int Status { get; } = status;
}

public class ErrorHandler(ILogger<ErrorHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception error, CancellationToken ct)
    {
        var (status, detail) = error switch
        {
            UserError e => (e.Status, e.Message),
            BadHttpRequestException e => (e.StatusCode, "اطلاعات فرستاده‌شده درست نیست."),
            _ => (500, "مشکلی در سامانه پیش آمد. دوباره امتحان کنید.")
        };
        if (status == 500) log.LogError(error, "Unhandled error on {Path}", http.Request.Path);
        await Results.Problem(detail: detail, statusCode: status).ExecuteAsync(http);
        return true;
    }
}
