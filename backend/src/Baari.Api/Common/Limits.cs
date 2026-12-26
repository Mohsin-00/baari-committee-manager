using System.Threading.RateLimiting;
using Baari.Api.Auth;

namespace Baari.Api.Common;

public static class Limits
{
    /// <summary>Signing in, signing up, resets and opening invite links: anything worth guessing at.</summary>
    public const string Guessable = "guessable";
    public const string Uploads = "uploads";

    public static void Add(IServiceCollection services, IConfiguration config)
    {
        var guessable = config.GetValue("RateLimits:GuessablePerMinute", 30);
        var uploads = config.GetValue("RateLimits:UploadsPerMinute", 30);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(Guessable, http => PerMinute(http.Connection.RemoteIpAddress?.ToString() ?? "unknown", guessable));
            options.AddPolicy(Uploads, http => PerMinute(http.User.Id().ToString(), uploads));
        });
    }

    private static RateLimitPartition<string> PerMinute(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
        });
}
