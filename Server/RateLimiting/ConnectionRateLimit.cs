using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Server.RateLimiting;

/// <summary>限制單一 IP 每分鐘建立 SignalR 連線的次數。</summary>
internal static class ConnectionRateLimit
{
    public const string PolicyName = "connections";

    public static void AddPolicy(RateLimiterOptions limiter)
    {
        limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        limiter.AddPolicy(PolicyName, context =>
        {
            // 帶有 id 的請求屬於已協商的連線（例如 long polling 的每次輪詢），不重複計算。
            if (context.Request.Query.ContainsKey("id"))
            {
                return RateLimitPartition.GetNoLimiter("");
            }

            var options = context.RequestServices.GetRequiredService<IOptions<RateLimitOptions>>().Value;
            return RateLimitPartition.GetFixedWindowLimiter(
                ClientIp.GetPartitionKey(context.Connection.RemoteIpAddress),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = options.ConnectionsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                });
        });
    }
}
