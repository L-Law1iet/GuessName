using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Server.Contracts;

namespace Server.Game;

/// <summary>
/// 管理所有房間。字典負責跨房間的併發，單一房間內的變動則以 <see cref="Room.Gate"/> 序列化。
/// 方法只回傳要推播的內容，實際傳送由 <see cref="RoomNotifier"/> 在鎖外進行。
/// </summary>
public sealed class RoomManager(IOptions<GameOptions> options, TimeProvider time)
{
    /// <summary>房號為 0000 到 9999 的 4 位數字。</summary>
    private const int RoomCodeCount = 10_000;

    // 可選的時限（秒）；另外可設為 null 代表不限時。
    private static readonly int[] TurnTimeLimits = [30, 60, 90];
    private static readonly int[] VoteTimeLimits = [15, 30, 60];

    /// <summary>讓「檢查數量」與「新增房間」不可分割，避免同時建立時超過上限。</summary>
    private readonly Lock _createGate = new();

    private readonly GameOptions _options = options.Value;
    private readonly ConcurrentDictionary<string, Room> _rooms = new();
    private readonly ConcurrentDictionary<string, Room> _roomsByConnection = new();

    /// <param name="creatorKey">建立者的 IP 分組鍵。</param>
    public JoinOutcome CreateRoom(string connectionId, string? nickname, string creatorKey)
    {
        var player = new Player(NormalizeNickname(nickname), connectionId);
        EnsureNotInRoom(connectionId);

        var room = AddRoom(player, creatorKey);

        lock (room.Gate)
        {
            _roomsByConnection[connectionId] = room;
            return Joined(room, player);
        }
    }

    private Room AddRoom(Player host, string creatorKey)
    {
        lock (_createGate)
        {
            // 同時確保一定還有空的房號，下面的迴圈才會結束。
            if (_rooms.Count >= Math.Min(_options.MaxRooms, RoomCodeCount))
            {
                throw new GameException(GameErrorCode.NoRoomAvailable);
            }
            if (_rooms.Values.Count(r => r.CreatorKey == creatorKey) >= _options.MaxRoomsPerIp)
            {
                throw new GameException(GameErrorCode.TooManyOpenRooms);
            }

            while (true)
            {
                var code = RandomNumberGenerator.GetInt32(RoomCodeCount).ToString("D4");
                var room = new Room(code, creatorKey, host, _options, time);
                if (_rooms.TryAdd(code, room))
                {
                    return room;
                }
            }
        }
    }

    public JoinOutcome JoinRoom(string connectionId, string? roomCode, string? nickname)
    {
        var player = new Player(NormalizeNickname(nickname), connectionId);
        EnsureNotInRoom(connectionId);
        var room = FindRoom(roomCode) ?? throw new GameException(GameErrorCode.RoomNotFound);

        lock (room.Gate)
        {
            if (room.Players.Count == 0)
            {
                throw new GameException(GameErrorCode.RoomNotFound);
            }
            if (room.Phase != GamePhase.Lobby)
            {
                throw new GameException(GameErrorCode.GameAlreadyStarted);
            }
            if (room.Players.Count >= _options.MaxPlayers)
            {
                throw new GameException(GameErrorCode.RoomFull);
            }
            if (room.Players.Exists(p =>
                string.Equals(p.Nickname, player.Nickname, StringComparison.OrdinalIgnoreCase)))
            {
                throw new GameException(GameErrorCode.NicknameTaken);
            }

            room.Players.Add(player);
            _roomsByConnection[connectionId] = room;
            return Joined(room, player);
        }
    }

    /// <summary>
    /// 以 session token 取回原本的座位；若舊連線還在，會由新連線取代。
    /// 房間不存在與憑證錯誤回傳相同的錯誤，避免被用來探測哪些房號存在。
    /// </summary>
    public JoinOutcome RejoinRoom(string connectionId, string? roomCode, string? sessionToken)
    {
        EnsureNotInRoom(connectionId);
        var room = FindRoom(roomCode) ?? throw new GameException(GameErrorCode.SessionNotFound);

        lock (room.Gate)
        {
            var player = room.Players.Find(p => p.SessionToken == sessionToken)
                ?? throw new GameException(GameErrorCode.SessionNotFound);

            var replaced = player.ConnectionId;
            if (replaced is not null)
            {
                _roomsByConnection.TryRemove(replaced, out _);
            }

            player.ConnectionId = connectionId;
            player.DisconnectedAt = null;
            _roomsByConnection[connectionId] = room;
            return Joined(room, player) with { ReplacedConnectionId = replaced };
        }
    }

    /// <summary>由房主在開始前設定每次行動的時限；null 代表不限時。</summary>
    public IReadOnlyList<PlayerUpdate> SetTurnTimeLimit(string connectionId, int? seconds) =>
        SetTimeLimit(connectionId, seconds, TurnTimeLimits, (room, limit) => room.TurnTimeLimit = limit);

    /// <summary>由房主在開始前設定每題投票的時限；null 代表不限時。</summary>
    public IReadOnlyList<PlayerUpdate> SetVoteTimeLimit(string connectionId, int? seconds) =>
        SetTimeLimit(connectionId, seconds, VoteTimeLimits, (room, limit) => room.VoteTimeLimit = limit);

    private IReadOnlyList<PlayerUpdate> SetTimeLimit(
        string connectionId, int? seconds, int[] allowed, Action<Room, TimeSpan?> apply) =>
        WithPlayer(connectionId, (room, player) =>
        {
            if (room.HostPlayerId != player.Id)
            {
                throw new GameException(GameErrorCode.NotHost);
            }
            if (room.Phase != GamePhase.Lobby)
            {
                throw new GameException(GameErrorCode.GameAlreadyStarted);
            }
            if (seconds is { } value && !allowed.Contains(value))
            {
                throw new GameException(GameErrorCode.InvalidTimeLimit);
            }

            apply(room, seconds is { } limit ? TimeSpan.FromSeconds(limit) : null);
        });

    public IReadOnlyList<PlayerUpdate> StartGame(string connectionId) =>
        WithPlayer(connectionId, (room, player) =>
        {
            if (room.HostPlayerId != player.Id)
            {
                throw new GameException(GameErrorCode.NotHost);
            }
            if (room.Phase != GamePhase.Lobby)
            {
                throw new GameException(GameErrorCode.GameAlreadyStarted);
            }
            if (room.Players.Count(p => p.ConnectionId is not null) < _options.MinPlayers)
            {
                throw new GameException(GameErrorCode.NotEnoughPlayers);
            }

            room.Phase = GamePhase.Submitting;
        });

    /// <summary>送出自己出的題目，每人每局限一次。</summary>
    public IReadOnlyList<PlayerUpdate> SubmitName(string connectionId, string? name) =>
        WithPlayer(connectionId, (room, player) =>
        {
            if (room.Phase != GamePhase.Submitting)
            {
                throw new GameException(GameErrorCode.NotSubmitting);
            }
            if (player.SubmittedName is not null)
            {
                throw new GameException(GameErrorCode.AlreadySubmitted);
            }

            room.SubmitName(player, NormalizeText(name, _options.MaxNameLength, GameErrorCode.InvalidName));
        });

    public IReadOnlyList<PlayerUpdate> AskQuestion(string connectionId, string? text) =>
        WithPlayer(connectionId, (room, player) =>
        {
            EnsureCanAct(room, player);
            room.Ask(player, NormalizeText(text, _options.MaxQuestionLength, GameErrorCode.InvalidQuestion));
        });

    public IReadOnlyList<PlayerUpdate> GuessName(string connectionId, string? name) =>
        WithPlayer(connectionId, (room, player) =>
        {
            EnsureCanAct(room, player);
            room.Guess(player, NormalizeText(name, _options.MaxNameLength, GameErrorCode.InvalidName));
        });

    /// <summary>結算後由房主重置房間，回到等待階段讓新玩家也能加入。</summary>
    public IReadOnlyList<PlayerUpdate> PlayAgain(string connectionId) =>
        WithPlayer(connectionId, (room, player) =>
        {
            if (room.HostPlayerId != player.Id)
            {
                throw new GameException(GameErrorCode.NotHost);
            }
            if (room.Phase != GamePhase.RoundOver)
            {
                throw new GameException(GameErrorCode.NotRoundOver);
            }

            room.ResetToLobby();
        });

    /// <summary>回答目前的問題。已猜中的玩家也要投票，每題限投一次。</summary>
    public IReadOnlyList<PlayerUpdate> SubmitVote(string connectionId, int questionId, VoteAnswer answer) =>
        WithPlayer(connectionId, (room, player) =>
        {
            // JSON 也接受數字，必須擋下未定義的值。
            if (!Enum.IsDefined(answer))
            {
                throw new GameException(GameErrorCode.InvalidVote);
            }
            if (room.CurrentQuestion is not { } question || question.Id != questionId)
            {
                throw new GameException(GameErrorCode.QuestionClosed);
            }
            if (question.Asker == player)
            {
                throw new GameException(GameErrorCode.CannotVoteOwnQuestion);
            }
            if (question.Votes.ContainsKey(player.Id))
            {
                throw new GameException(GameErrorCode.AlreadyVoted);
            }

            room.Vote(player, answer);
        });

    public IReadOnlyList<PlayerUpdate> LeaveRoom(string connectionId) =>
        WithPlayer(connectionId, (room, player) =>
        {
            _roomsByConnection.TryRemove(connectionId, out _);
            RemovePlayers(room, [player]);
        });

    /// <summary>標記斷線並保留座位，逾時後才由 <see cref="RemoveExpiredPlayers"/> 移除。</summary>
    public IReadOnlyList<PlayerUpdate> Disconnect(string connectionId)
    {
        // 從未入房、已離開，或已被新連線取代。
        if (!_roomsByConnection.TryRemove(connectionId, out var room))
        {
            return [];
        }

        lock (room.Gate)
        {
            var player = room.Players.Find(p => p.ConnectionId == connectionId);
            if (player is null)
            {
                return [];
            }

            player.ConnectionId = null;
            player.DisconnectedAt = time.GetUtcNow();
            return room.CreateUpdates();
        }
    }

    /// <summary>移除斷線逾時的玩家，沒有人的房間會一併關閉。</summary>
    public IReadOnlyList<PlayerUpdate> RemoveExpiredPlayers()
    {
        var deadline = time.GetUtcNow() - _options.DisconnectGracePeriod;
        var updates = new List<PlayerUpdate>();

        foreach (var room in _rooms.Values)
        {
            lock (room.Gate)
            {
                var expired = room.Players.FindAll(p => p.DisconnectedAt <= deadline);
                if (expired.Count == 0)
                {
                    continue;
                }

                RemovePlayers(room, expired);
                updates.AddRange(room.CreateUpdates());
            }
        }

        return updates;
    }

    /// <summary>關閉閒置過久的房間，回傳仍在線、需要通知的連線。</summary>
    public IReadOnlyList<string> CloseIdleRooms()
    {
        var deadline = time.GetUtcNow() - _options.RoomIdleTimeout;
        var connections = new List<string>();

        foreach (var room in _rooms.Values)
        {
            lock (room.Gate)
            {
                if (room.LastActivityAt > deadline)
                {
                    continue;
                }

                foreach (var connectionId in room.Players.Select(p => p.ConnectionId).OfType<string>())
                {
                    _roomsByConnection.TryRemove(connectionId, out _);
                    connections.Add(connectionId);
                }
                RemovePlayers(room, [.. room.Players]);
            }
        }

        return connections;
    }

    /// <summary>推進所有行動或投票已逾時的房間。</summary>
    public IReadOnlyList<PlayerUpdate> AdvanceTimedOutRooms()
    {
        var updates = new List<PlayerUpdate>();

        foreach (var room in _rooms.Values)
        {
            lock (room.Gate)
            {
                if (room.AdvanceIfTimedOut())
                {
                    updates.AddRange(room.CreateUpdates());
                }
            }
        }

        return updates;
    }

    private IReadOnlyList<PlayerUpdate> WithPlayer(string connectionId, Action<Room, Player> action)
    {
        if (!_roomsByConnection.TryGetValue(connectionId, out var room))
        {
            throw new GameException(GameErrorCode.NotInRoom);
        }

        lock (room.Gate)
        {
            var player = room.Players.Find(p => p.ConnectionId == connectionId)
                ?? throw new GameException(GameErrorCode.NotInRoom);
            action(room, player);
            room.Touch();
            return room.CreateUpdates();
        }
    }

    /// <summary>提問與猜名字共用的前提：輪到自己，且沒有進行中的投票。</summary>
    private static void EnsureCanAct(Room room, Player player)
    {
        if (room.Phase != GamePhase.Playing)
        {
            throw new GameException(GameErrorCode.NotPlaying);
        }
        if (room.CurrentPlayerId != player.Id)
        {
            throw new GameException(GameErrorCode.NotYourTurn);
        }
        if (room.CurrentQuestion is not null)
        {
            throw new GameException(GameErrorCode.QuestionPending);
        }
    }

    private void RemovePlayers(Room room, IReadOnlyCollection<Player> players)
    {
        room.Remove(players);
        if (room.Players.Count == 0)
        {
            _rooms.TryRemove(room.Code, out _);
        }
    }

    private static JoinOutcome Joined(Room room, Player player)
    {
        room.Touch();
        return new(new JoinRoomResult(room.Code, player.Id, player.SessionToken), room.CreateUpdates());
    }

    private void EnsureNotInRoom(string connectionId)
    {
        if (_roomsByConnection.ContainsKey(connectionId))
        {
            throw new GameException(GameErrorCode.AlreadyInRoom);
        }
    }

    private Room? FindRoom(string? roomCode) =>
        _rooms.GetValueOrDefault(roomCode?.Trim() ?? "");

    private string NormalizeNickname(string? nickname) =>
        NormalizeText(nickname, _options.MaxNicknameLength, GameErrorCode.InvalidNickname);

    private static string NormalizeText(string? text, int maxLength, GameErrorCode error)
    {
        var trimmed = text?.Trim() ?? "";
        return trimmed.Length > 0 && trimmed.Length <= maxLength
            ? trimmed
            : throw new GameException(error);
    }
}

/// <param name="ReplacedConnectionId">被這次重新加入擠掉的舊連線。</param>
public sealed record JoinOutcome(
    JoinRoomResult Result,
    IReadOnlyList<PlayerUpdate> Updates,
    string? ReplacedConnectionId = null);
