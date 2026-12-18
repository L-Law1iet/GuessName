using Server.Contracts;

namespace Server.Game;

/// <summary>正在投票的問題。</summary>
internal sealed class Question(int id, Player asker, string text)
{
    public int Id { get; } = id;
    public Player Asker { get; } = asker;
    public string Text { get; } = text;

    /// <summary>每位玩家的回答（玩家 ID → 回答）。</summary>
    public Dictionary<string, VoteAnswer> Votes { get; } = [];
}
