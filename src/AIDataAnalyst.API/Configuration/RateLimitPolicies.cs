using System.Globalization;
using System.Threading.RateLimiting;
using AIDataAnalyst.Application.Dtos.Common;
using Microsoft.AspNetCore.RateLimiting;

namespace AIDataAnalyst.API.Controllers;

/// <summary>Names of the rate-limiting policies, so controllers and setup cannot drift apart.</summary>
public static class RateLimitPolicies
{
    /// <summary>Uploads: expensive to store and to profile.</summary>
    public const string Upload = "upload";

    /// <summary>Endpoints that may call a language model, and therefore cost money per request.</summary>
    public const string Ai = "ai";
}

/// <summary>Configures rate limiting.</summary>
/// <remarks>
/// Two named policies rather than one global limit, because the endpoints differ by orders of
/// magnitude in cost. Reading a stored profile is a database round trip; running an analysis is a
/// paid model call. A limit loose enough for the first is useless for the second.
/// </remarks>
public static class RateLimitingSetup
{
    public static IServiceCollection AddApiRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var limits = configuration.GetSection(RateLimitSettings.SectionName).Get<RateLimitSettings>()
                     ?? new RateLimitSettings();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // A global limit catches everything not covered by a named policy, so a new endpoint is
            // protected by default rather than by remembering to add an attribute.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    GetPartitionKey(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.GlobalPermitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                        QueueLimit = 0
                    }));

            options.AddPolicy(RateLimitPolicies.Upload, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    GetPartitionKey(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.UploadPermitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));

            options.AddPolicy(RateLimitPolicies.Ai, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    GetPartitionKey(context),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.AiPermitsPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));

            options.OnRejected = async (context, cancellationToken) =>
            {
                // Retry-After turns a rejection into something a client can act on rather than
                // retry blindly against.
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)retryAfter.TotalSeconds).ToString(NumberFormatInfo.InvariantInfo);
                }

                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;

                await context.HttpContext.Response.WriteAsJsonAsync(
                    ApiResponse.Fail(
                        "Too many requests. Wait a moment and try again.",
                        "rate_limited"),
                    cancellationToken);
            };
        });

        return services;
    }

    /// <summary>
    /// Partitions by client IP.
    /// </summary>
    /// <remarks>
    /// The right key once authentication exists is the user id; until then the remote address is
    /// what there is. Behind a proxy this needs forwarded headers configured, or every client
    /// shares one partition — which is why the deployment notes call that out.
    /// </remarks>
    private static string GetPartitionKey(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

/// <summary>
/// Per-client request budgets, bound from the <c>RateLimiting</c> section.
/// </summary>
/// <remarks>
/// Configurable rather than constant because the right numbers depend on the deployment — a demo
/// instance, an internal tool and a public service want very different limits — and so the
/// integration tests can raise them instead of tripping over them.
/// </remarks>
public sealed class RateLimitSettings
{
    public const string SectionName = "RateLimiting";

    public int GlobalPermitsPerMinute { get; set; } = 240;

    public int UploadPermitsPerMinute { get; set; } = 10;

    public int AiPermitsPerMinute { get; set; } = 20;
}
