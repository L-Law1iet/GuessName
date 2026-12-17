namespace Server.Game;

public sealed class GameOptions
{
    /// <summary>錯排至少需要 2 人。</summary>
    public int MinPlayers { get; set; } = 2;

    public int MaxPlayers { get; set; } = 10;

    public int MaxNicknameLength { get; set; } = 12;

    /// <summary>題目（人名）的長度上限。</summary>
    public int MaxNameLength { get; set; } = 30;

    public int MaxQuestionLength { get; set; } = 100;

    /// <summary>斷線後保留座位的時間，讓重新整理或短暫斷網的玩家可以回來。</summary>
    public TimeSpan DisconnectGracePeriod { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan CleanupInterval { get; set; } = TimeSpan.FromSeconds(5);
}
