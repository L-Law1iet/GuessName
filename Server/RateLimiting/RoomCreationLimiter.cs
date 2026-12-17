using System.Net;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Server.RateLimiting;

/// <summary>
/// 限制單一 IP 每分鐘建立房間的次數。
/// 建立房間是在既有的 WebSocket 連線中呼叫，不會產生 HTTP 請求，
/// rate limiting middleware 攔不到，因此由 Hub 直接檢查。
/// </summary>
public sealed class RoomCreationLimiter(IOptions<RateLimitOptions> options) : IDisposable
{
    private readonly PartitionedRateLimiter<IPAddress?> _limiter =
        PartitionedRateLimiter.Create<IPAddress?, string>(address =>
            RateLimitPartition.GetFixedWindowLimiter(
                ClientIp.GetPartitionKey(address),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = options.Value.RoomCreationsPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                }));

    public bool TryAcquire(IPAddress? address)
    {
        using var lease = _limiter.AttemptAcquire(address);
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
