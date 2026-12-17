using Server.Game;

namespace Server.Hubs;

/// <summary>定期檢查行動與投票的時限，時間到就換下一位並通知同房所有人。</summary>
public sealed class TimeLimitMonitor(
    RoomManager rooms,
    RoomNotifier notifier,
    ILogger<TimeLimitMonitor> logger) : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(250);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CheckInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await notifier.PublishAsync(rooms.AdvanceTimedOutRooms());
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "處理逾時時發生錯誤");
            }
        }
    }
}
