using System.Security.Claims;
using System.Threading.RateLimiting;
using ActionTracker.API.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ActionTracker.API.Extensions;

/// <summary>
/// WO-2026-13 O-6 (Q11, owner decision 2): the rate limit of the Outlook add-in's two convert routes —
/// <b>30 requests per signed-in user per 10 minutes</b>, both routes together, with ASP.NET Core's
/// built-in limiter (no package). A sliding window of ten one-minute segments, no queue: the 31st
/// request inside any 10 minutes is answered 429 with <see cref="TooManyMessage"/> and a
/// <c>Retry-After</c> header, and nothing is created. Every request that reaches the routes counts —
/// also one the route then refuses (400 / 403 / 404); requests refused by sign-in or the permission
/// policies never reach the limiter (<c>UseRateLimiter</c> runs after <c>UseAuthorization</c>).
/// The counts are kept in the API process's memory: a restart starts them again.
/// </summary>
public static class OutlookAddinRateLimiting
{
    public const string ConvertPolicy = "outlook-addin-convert";
    public const int PermitLimit = 30;
    public const int SegmentsPerWindow = 10;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    public const string TooManyMessage =
        "Too many records created from Outlook: at most 30 in 10 minutes. Wait a few minutes, then try again.";

    public static IServiceCollection AddOutlookAddinRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(ConvertPolicy, context => RateLimitPartition.GetSlidingWindowLimiter(
                PartitionKey(context), _ => LimiterOptions()));
            options.OnRejected = OnRejectedAsync;
        });
        return services;
    }

    /// <summary>Each user's limiter: 30 permits in a sliding 10-minute window of ten segments, no queue.</summary>
    public static SlidingWindowRateLimiterOptions LimiterOptions() => new()
    {
        PermitLimit = PermitLimit,
        Window = Window,
        SegmentsPerWindow = SegmentsPerWindow,
        QueueLimit = 0,
        AutoReplenishment = true,
    };

    /// <summary>One bucket per signed-in user (the token's user id); the routes need a signed-in user.</summary>
    public static string PartitionKey(HttpContext context) =>
        context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value is { Length: > 0 } id ? "user:" + id : "anonymous";

    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken ct)
    {
        var http = context.HttpContext;
        var retryAfter = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) && wait > TimeSpan.Zero
            ? wait
            : Window / SegmentsPerWindow;
        http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();

        http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(OutlookAddinRateLimiting))
            .LogWarning("Outlook add-in: a conversion by user {UserId} was refused by the rate limit",
                http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty);

        // The API's own JSON options, so the body reads like every other refusal ({ success, message }).
        var json = http.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
        await http.Response.WriteAsJsonAsync(ApiResponse<object>.Fail(TooManyMessage), json, ct);
    }
}
