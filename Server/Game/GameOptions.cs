namespace Server.Game;

public sealed class GameOptions
{
    /// <summary>同時存在的房間數上限；房號只有 4 位數字，最多不會超過 10000。</summary>
    public int MaxRooms { get; set; } = 20;

    /// <summary>單一 IP 建立的房間可同時存在的數量，避免少數人佔滿所有房間。</summary>
    public int MaxRoomsPerIp { get; set; } = 3;

    /// <summary>錯排至少需要 2 人。</summary>
    public int MinPlayers { get; set; } = 2;

    public int MaxPlayers { get; set; } = 10;

    public int MaxNicknameLength { get; set; } = 12;

    /// <summary>題目（人名）的長度上限。</summary>
    public int MaxNameLength { get; set; } = 30;

    public int MaxQuestionLength { get; set; } = 50;

    /// <summary>斷線後保留座位的時間，讓重新整理或短暫斷網的玩家可以回來。</summary>
    public TimeSpan DisconnectGracePeriod { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>沒有任何玩家操作超過這段時間，就關閉房間。</summary>
    public TimeSpan RoomIdleTimeout { get; set; } = TimeSpan.FromMinutes(30);

    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromSeconds(5);
}
