using System.Text.Json.Serialization;

namespace Server.Contracts;

[JsonConverter(typeof(JsonStringEnumConverter<TurnKind>))]
public enum TurnKind
{
    Ask,
    Guess,

    /// <summary>行動時間用完，自動跳過。</summary>
    Timeout,
}

/// <param name="PlayerNickname">行動當下的暱稱；玩家之後離開房間仍可顯示。</param>
/// <param name="Text">提問內容或猜測的人名；Timeout 時為空字串。</param>
/// <param name="YesCount">「是」的票數；僅 Ask 有值。投票逾時未回答的人不計入任何一方。</param>
/// <param name="NoCount">「不是」的票數；僅 Ask 有值。</param>
/// <param name="UnclearCount">「不明白」的票數；僅 Ask 有值。</param>
/// <param name="IsCorrect">是否猜中；僅 Guess 有值。</param>
public sealed record TurnResultDto(
    TurnKind Kind,
    string PlayerId,
    string PlayerNickname,
    string Text,
    int? YesCount,
    int? NoCount,
    int? UnclearCount,
    bool? IsCorrect);
