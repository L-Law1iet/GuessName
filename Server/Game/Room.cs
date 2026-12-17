using Server.Contracts;

namespace Server.Game;

/// <summary>單一房間的狀態。所有成員都必須在持有 <see cref="Gate"/> 時存取。</summary>
internal sealed class Room(string code, Player host, GameOptions options)
{
    private long _version;
    private int _lastQuestionId;
    private readonly List<TurnResultDto> _history = [];

    /// <summary>本局已排定的最後名次；玩家中途離開不會讓後面的人遞補。</summary>
    private int _lastRank;

    public Lock Gate { get; } = new();
    public string Code { get; } = code;
    public GamePhase Phase { get; set; } = GamePhase.Lobby;
    public string HostPlayerId { get; private set; } = host.Id;

    /// <summary>依加入順序排列。清空後代表房間已關閉，不可再加入。</summary>
    public List<Player> Players { get; } = [host];

    /// <summary>目前行動玩家；非 Playing 階段為 null。</summary>
    public string? CurrentPlayerId { get; private set; }

    /// <summary>正在投票的問題；沒有進行中的投票時為 null。</summary>
    public Question? CurrentQuestion { get; private set; }

    /// <summary>記錄題目；最後一位玩家送出後會立即分配並進入 Playing。</summary>
    public void SubmitName(Player player, string name)
    {
        player.SubmittedName = name;
        StartPlayingIfAllSubmitted();
    }

    public void Ask(Player asker, string text) =>
        CurrentQuestion = new Question(++_lastQuestionId, asker, text);

    /// <summary>記錄回答；最後一票投出後會寫入歷史並輪到下一位。</summary>
    public void Vote(Player voter, bool isYes)
    {
        CurrentQuestion!.Votes[voter.Id] = isYes;
        CompleteQuestionIfAllVoted();
    }

    /// <summary>比對猜測的人名（不分大小寫）；猜中則排定名次，接著換下一位或結束該局。</summary>
    public void Guess(Player player, string name)
    {
        var isCorrect = string.Equals(name, player.AssignedName, StringComparison.OrdinalIgnoreCase);
        _history.Add(new TurnResultDto(
            TurnKind.Guess, player.Id, player.Nickname, name, YesCount: null, NoCount: null, isCorrect));

        if (isCorrect)
        {
            player.IsFinished = true;
            player.Rank = ++_lastRank;
        }

        if (!EndRoundIfDecided())
        {
            PassTurn();
        }
    }

    /// <summary>清除該局的所有資料，回到等待階段。</summary>
    public void ResetToLobby()
    {
        Phase = GamePhase.Lobby;
        _history.Clear();
        foreach (var player in Players)
        {
            player.SubmittedName = null;
            player.AssignedName = null;
            player.IsFinished = false;
            player.Rank = null;
        }
    }

    /// <summary>移除玩家。同時離開的人必須一次傳入，避免中途狀態誤觸發開局或結算。</summary>
    public void Remove(IReadOnlyCollection<Player> leaving)
    {
        // 行動中的玩家離開時，回合交給順位在後、留下來且尚未猜中的玩家。
        var next = PlayersFromCurrent().FirstOrDefault(p => !leaving.Contains(p) && !p.IsFinished);

        Players.RemoveAll(leaving.Contains);
        if (Players.Count == 0)
        {
            return;
        }

        if (!Players.Exists(p => p.Id == HostPlayerId))
        {
            HostPlayerId = (Players.Find(p => p.ConnectionId is not null) ?? Players[0]).Id;
        }

        switch (Phase)
        {
            // 人數不足就無法錯排，退回等待階段讓其他人可以再加入。
            case GamePhase.Submitting when Players.Count < options.MinPlayers:
                ResetToLobby();
                break;

            // 離開的可能正是最後一位還沒出題的人。
            case GamePhase.Submitting:
                StartPlayingIfAllSubmitted();
                break;

            case GamePhase.Playing when !EndRoundIfDecided():
                CurrentPlayerId = next?.Id;
                if (CurrentQuestion is { } question && leaving.Contains(question.Asker))
                {
                    // 提問者離開，答案已經沒有意義，直接作廢。
                    CurrentQuestion = null;
                }
                // 離開的可能正是最後一位還沒投票的人；離開前已投的票仍然計入。
                CompleteQuestionIfAllVoted();
                break;
        }
    }

    /// <summary>只剩 1 位（或更少）玩家尚未猜中時結束該局。</summary>
    private bool EndRoundIfDecided()
    {
        if (Players.Count(p => !p.IsFinished) > 1)
        {
            return false;
        }

        if (Players.Find(p => !p.IsFinished) is { } last)
        {
            last.Rank = ++_lastRank;
        }

        Phase = GamePhase.RoundOver;
        CurrentPlayerId = null;
        CurrentQuestion = null;
        return true;
    }

    private void PassTurn() =>
        CurrentPlayerId = PlayersFromCurrent().Skip(1).First(p => !p.IsFinished).Id;

    private void CompleteQuestionIfAllVoted()
    {
        if (CurrentQuestion is not { } question
            || Players.Exists(p => p != question.Asker && !question.Votes.ContainsKey(p.Id)))
        {
            return;
        }

        var yesCount = question.Votes.Values.Count(isYes => isYes);
        _history.Add(new TurnResultDto(
            TurnKind.Ask,
            question.Asker.Id,
            question.Asker.Nickname,
            question.Text,
            yesCount,
            question.Votes.Count - yesCount,
            IsCorrect: null));
        CurrentQuestion = null;
        PassTurn();
    }

    /// <summary>從目前行動玩家開始，依回合順序繞一圈；沒有行動玩家時為空。</summary>
    private IEnumerable<Player> PlayersFromCurrent()
    {
        var turn = Players.FindIndex(p => p.Id == CurrentPlayerId);
        return turn < 0 ? [] : Players.Skip(turn).Concat(Players.Take(turn));
    }

    private void StartPlayingIfAllSubmitted()
    {
        if (Players.Exists(p => p.SubmittedName is null))
        {
            return;
        }

        var names = Players.ConvertAll(p => p.SubmittedName!);
        var order = Derangement.Create(names);
        for (var i = 0; i < Players.Count; i++)
        {
            Players[i].AssignedName = names[order[i]];
        }

        _lastRank = 0;
        Phase = GamePhase.Playing;
        CurrentPlayerId = Players[0].Id;
    }

    /// <summary>為每位在線玩家各產生一份客製化狀態。</summary>
    public IReadOnlyList<PlayerUpdate> CreateUpdates()
    {
        _version++;
        return [.. Players
            .Where(p => p.ConnectionId is not null)
            .Select(p => new PlayerUpdate(p.ConnectionId!, ToDto(p.Id)))];
    }

    public RoomStateDto ToDto(string viewerId) => new(
        Code,
        _version,
        Phase,
        viewerId,
        HostPlayerId,
        options.MinPlayers,
        options.MaxPlayers,
        [.. Players.Select(p => ToDto(p, viewerId))],
        CurrentPlayerId,
        // DTO 會在鎖外序列化，集合必須複製一份。
        CurrentQuestion is { } question
            ? new QuestionDto(question.Id, question.Asker.Id, question.Text, [.. question.Votes.Keys])
            : null,
        [.. _history]);

    private PlayerDto ToDto(Player player, string viewerId)
    {
        // 資訊隱藏的唯一關卡：自己的題目在猜中或該局結束前不得離開後端。
        var canSeeName = player.Id != viewerId || player.IsFinished || Phase == GamePhase.RoundOver;

        return new PlayerDto(
            player.Id,
            player.Nickname,
            player.ConnectionId is not null,
            player.SubmittedName is not null,
            player.IsFinished,
            player.Rank,
            canSeeName ? player.AssignedName : null);
    }
}

/// <summary>要送給某一條連線的狀態。</summary>
public sealed record PlayerUpdate(string ConnectionId, RoomStateDto State);
