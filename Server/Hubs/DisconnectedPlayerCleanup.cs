using Microsoft.Extensions.Options;
using Server.Game;

namespace Server.Hubs;

/// <summary>定期移除斷線逾時的玩家並通知同房其他人。</summary>
public sealed class DisconnectedPlayerCleanup(
    RoomManager rooms,
    RoomNotifier notifier,
    IOptions<GameOptions> options,
    ILogger<DisconnectedPlayerCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.CleanupInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await notifier.PublishAsync(rooms.RemoveExpiredPlayers());
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "清理斷線玩家時發生錯誤");
            }
        }
    }
}
