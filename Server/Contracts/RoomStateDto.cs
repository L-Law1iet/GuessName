namespace Server.Contracts;

/// <summary>
/// 針對「單一觀看者」客製化的房間狀態，不可把同一份內容廣播給多位玩家。
/// </summary>
/// <param name="Version">同一房間內遞增；前端用來丟棄較晚送達的舊狀態。</param>
/// <param name="SelfPlayerId">這份狀態的觀看者。</param>
/// <param name="TurnTimeLimitSeconds">每次行動（提問或猜名字）的時限；null 代表不限時。</param>
/// <param name="VoteTimeLimitSeconds">每題投票的時限；null 代表不限時。</param>
/// <param name="RemainingMs">
/// 產生這份狀態時，目前的行動或投票剩餘的毫秒數；沒有在計時時為 null。
/// 使用剩餘時間而非時刻，避免受玩家裝置的時鐘誤差影響。
/// </param>
/// <param name="Players">依加入順序排列，也就是回合順序。</param>
/// <param name="CurrentPlayerId">目前行動玩家；非 Playing 階段為 null。</param>
/// <param name="CurrentQuestion">正在投票的問題；沒有進行中的投票時為 null。</param>
/// <param name="History">本局已結束的回合，由舊到新排列。</param>
public sealed record RoomStateDto(
    string RoomCode,
    long Version,
    GamePhase Phase,
    string SelfPlayerId,
    string HostPlayerId,
    int MinPlayers,
    int MaxPlayers,
    int? TurnTimeLimitSeconds,
    int? VoteTimeLimitSeconds,
    int? RemainingMs,
    IReadOnlyList<PlayerDto> Players,
    string? CurrentPlayerId,
    QuestionDto? CurrentQuestion,
    IReadOnlyList<TurnResultDto> History);

/// <param name="Rank">依猜中順序排定的名次；尚未猜中時為 null，結算時最後一位未猜中者為最後一名。</param>
/// <param name="AssignedName">
/// 該玩家分配到的題目。尚未分配時為 null；
/// 若這位玩家就是觀看者本人，則在猜中或該局結束前也必須為 null。
/// </param>
public sealed record PlayerDto(
    string Id,
    string Nickname,
    bool IsConnected,
    bool HasSubmitted,
    bool IsFinished,
    int? Rank,
    string? AssignedName);

/// <param name="Id">投票時須帶回，避免遲到的票誤投到下一題。</param>
/// <param name="VotedPlayerIds">已投票的玩家；投票結束前不透露各自的選擇與票數。</param>
public sealed record QuestionDto(
    int Id,
    string AskerId,
    string Text,
    IReadOnlyList<string> VotedPlayerIds);
