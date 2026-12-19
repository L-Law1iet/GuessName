using Server.Contracts;

namespace Server.Game;

/// <summary>單一房間的狀態。所有成員都必須在持有 <see cref="Gate"/> 時存取。</summary>
internal sealed class Room(string code, string creatorKey, Player host, GameOptions options, TimeProvider time)
{
    private long _version;
    private int _lastQuestionId;
    private readonly List<TurnResultDto> _history = [];

    /// <summary>本局已排定的最後名次；玩家中途離開不會讓後面的人遞補。</summary>
    private int _lastRank;

    /// <summary>目前的行動或投票的截止時間；兩者不會同時進行。沒有在計時時為 null。</summary>
    private DateTimeOffset? _deadline;

    public Lock Gate { get; } = new();
    public string Code { get; } = code;

    /// <summary>建立者的 IP 分組鍵，用來計算每個 IP 擁有的房間數；即使建立者離開也不變。</summary>
    public string CreatorKey { get; } = creatorKey;
    public GamePhase Phase { get; set; } = GamePhase.Lobby;
    public string HostPlayerId { get; private set; } = host.Id;

    /// <summary>依加入順序排列。清空後代表房間已關閉，不可再加入。</summary>
    public List<Player> Players { get; } = [host];

    /// <summary>最後一次由玩家主動操作的時間；斷線與逾時自動換人不算。</summary>
    public DateTimeOffset LastActivityAt { get; private set; } = time.GetUtcNow();

    public void Touch() => LastActivityAt = time.GetUtcNow();

    /// <summary>每次行動的時限，跨局保留；null 代表不限時。</summary>
    public TimeSpan? TurnTimeLimit { get; set; }

    /// <summary>每題投票的時限，跨局保留；null 代表不限時。</summary>
    public TimeSpan? VoteTimeLimit { get; set; }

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

    public void Ask(Player asker, string text)
    {
        CurrentQuestion = new Question(++_lastQuestionId, asker, text);
        // 行動已完成，改為計算投票時間。
        _deadline = time.GetUtcNow() + VoteTimeLimit;
    }

    /// <summary>記錄回答；最後一票投出後會寫入歷史並輪到下一位。</summary>
    public void Vote(Player voter, VoteAnswer answer)
    {
        CurrentQuestion!.Votes[voter.Id] = answer;
        CompleteQuestionIfAllVoted();
    }

    /// <summary>比對猜測的人名（見 <see cref="PersonNameComparer"/>）；猜中則排定名次，接著換下一位或結束該局。</summary>
    public void Guess(Player player, string name)
    {
        var isCorrect = player.AssignedName is { } answer && PersonNameComparer.Instance.Equals(name, answer);
        _history.Add(new TurnResultDto(
            TurnKind.Guess, player.Id, player.Nickname, name, YesCount: null, NoCount: null, UnclearCount: null, isCorrect));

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

    /// <summary>
    /// 若目前的行動或投票已逾時，換下一位並回傳 true。
    /// 投票逾時會以已收到的票結算，沒有回答的人視為棄權。
    /// </summary>
    public bool AdvanceIfTimedOut()
    {
        if (_deadline is not { } deadline || time.GetUtcNow() < deadline)
        {
            return false;
        }

        if (CurrentQuestion is { } question)
        {
            CompleteQuestion(question);
            return true;
        }

        // 整輪都沒人行動時只保留最近一輪的逾時紀錄，避免閒置的房間讓歷史無限增長。
        var idleRound = Players.Count;
        if (_history.Count >= idleRound
            && _history.TakeLast(idleRound).All(t => t.Kind == TurnKind.Timeout))
        {
            _history.RemoveAt(_history.Count - idleRound);
        }

        var player = Players.Find(p => p.Id == CurrentPlayerId)!;
        _history.Add(new TurnResultDto(
            TurnKind.Timeout, player.Id, player.Nickname, Text: "", YesCount: null, NoCount: null, UnclearCount: null, IsCorrect: null));
        PassTurn();
        return true;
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
                // 離開的不是行動中的玩家時，不可重新計時。
                if (next!.Id != CurrentPlayerId)
                {
                    StartTurn(next);
                }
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
        _deadline = null;
        return true;
    }

    private void PassTurn() =>
        StartTurn(PlayersFromCurrent().Skip(1).First(p => !p.IsFinished));

    private void StartTurn(Player player)
    {
        CurrentPlayerId = player.Id;
        _deadline = time.GetUtcNow() + TurnTimeLimit;
    }

    private void CompleteQuestionIfAllVoted()
    {
        if (CurrentQuestion is not { } question
            || Players.Exists(p => p != question.Asker && !question.Votes.ContainsKey(p.Id)))
        {
            return;
        }

        CompleteQuestion(question);
    }

    /// <summary>將目前的票數寫入歷史，並輪到下一位。</summary>
    private void CompleteQuestion(Question question)
    {
        int Count(VoteAnswer answer) => question.Votes.Values.Count(a => a == answer);
        _history.Add(new TurnResultDto(
            TurnKind.Ask,
            question.Asker.Id,
            question.Asker.Nickname,
            question.Text,
            Count(VoteAnswer.Yes),
            Count(VoteAnswer.No),
            Count(VoteAnswer.Unclear),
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
        StartTurn(Players[0]);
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
        (int?)TurnTimeLimit?.TotalSeconds,
        (int?)VoteTimeLimit?.TotalSeconds,
        _deadline is { } deadline
            ? (int)Math.Max(0, (deadline - time.GetUtcNow()).TotalMilliseconds)
            : null,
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
