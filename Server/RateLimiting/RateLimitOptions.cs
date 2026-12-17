namespace Server.RateLimiting;

/// <summary>以單一 IP 為單位的流量限制。</summary>
public sealed class RateLimitOptions
{
    public int RoomCreationsPerMinute { get; set; } = 5;

    /// <summary>在 <see cref="WrongRoomCodeWindow"/> 內可輸入不存在房號的次數。</summary>
    public int WrongRoomCodesPerWindow { get; set; } = 10;

    public TimeSpan WrongRoomCodeWindow { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>包含重新整理與斷線重連；同一個家用網路的玩家會共用額度，不宜過低。</summary>
    public int ConnectionsPerMinute { get; set; } = 60;
}
