namespace Server.Game;

/// <summary>正在投票的問題。</summary>
internal sealed class Question(int id, Player asker, string text)
{
    public int Id { get; } = id;
    public Player Asker { get; } = asker;
    public string Text { get; } = text;

    /// <summary>每位玩家的回答（玩家 ID → 是否回答「是」）。</summary>
    public Dictionary<string, bool> Votes { get; } = [];
}
