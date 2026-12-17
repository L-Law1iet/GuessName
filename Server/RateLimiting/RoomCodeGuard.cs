using System.Net;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using Server.Contracts;
using Server.Game;

namespace Server.RateLimiting;

/// <summary>
/// 防止亂試房號。只有輸入不存在的房號才扣額度，正常加入不受影響；
/// 額度用完後連正確的房號也一律拒絕，避免透露房間是否存在。
/// </summary>
public sealed class RoomCodeGuard(IOptions<RateLimitOptions> options) : IDisposable
{
    private readonly Lock _gate = new();

    private readonly PartitionedRateLimiter<IPAddress?> _failures =
        PartitionedRateLimiter.Create<IPAddress?, string>(address =>
            RateLimitPartition.GetFixedWindowLimiter(
                ClientIp.GetPartitionKey(address),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = options.Value.WrongRoomCodesPerWindow,
                    Window = options.Value.WrongRoomCodeWindow,
                }));

    public JoinOutcome Join(IPAddress? address, Func<JoinOutcome> join)
    {
        // 「檢查額度、加入、扣額度」必須不可分割，否則可用大量連線同時嘗試來超出上限。
        lock (_gate)
        {
            // 取得 0 個額度只會檢查是否還有剩，不會扣除。
            using (var remaining = _failures.AttemptAcquire(address, permitCount: 0))
            {
                if (!remaining.IsAcquired)
                {
                    throw new GameException(GameErrorCode.TooManyWrongRoomCodes);
                }
            }

            try
            {
                return join();
            }
            catch (GameException ex) when (ex.Code == GameErrorCode.RoomNotFound)
            {
                _failures.AttemptAcquire(address).Dispose();
                throw;
            }
        }
    }

    public void Dispose() => _failures.Dispose();
}
