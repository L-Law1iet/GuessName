using Microsoft.Extensions.Options;
using Server.Game;

namespace Server.Hubs;

/// <summary>定期移除斷線逾時的玩家、關閉閒置過久的房間，並通知受影響的人。</summary>
public sealed class RoomCleanup(
    RoomManager rooms,
    RoomNotifier notifier,
    IOptions<GameOptions> options,
    ILogger<RoomCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.CleanupInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await notifier.PublishAsync(rooms.RemoveExpiredPlayers());
                await notifier.RoomClosedAsync(rooms.CloseIdleRooms());
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "清理房間時發生錯誤");
            }
        }
    }
}
