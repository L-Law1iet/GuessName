using Microsoft.Extensions.Options;
using Server.Contracts;
using Server.Game;

namespace Server.Tests;

public class RoomManagerTests
{
    private readonly ManualTime _time = new();
    private readonly GameOptions _options = new();
    private readonly RoomManager _rooms;

    public RoomManagerTests() => _rooms = new RoomManager(Options.Create(_options), _time);

    private string CreateRoom(string connection = "c1", string nickname = "小明") =>
        _rooms.CreateRoom(connection, nickname, $"ip-{connection}").Result.RoomCode;

    private static void AssertError(GameErrorCode expected, Action action) =>
        Assert.Equal(expected, Assert.Throws<GameException>(action).Code);

    [Fact]
    public void CreateRoom_returns_four_digit_code_and_makes_creator_host()
    {
        var outcome = _rooms.CreateRoom("c1", "  小明 ", "ip");

        Assert.Matches("^[0-9]{4}$", outcome.Result.RoomCode);
        var state = Assert.Single(outcome.Updates).State;
        Assert.Equal(GamePhase.Lobby, state.Phase);
        Assert.Equal(outcome.Result.PlayerId, state.HostPlayerId);
        Assert.Equal("小明", Assert.Single(state.Players).Nickname);
    }

    [Fact]
    public void JoinRoom_ignores_whitespace_around_code_and_updates_everyone()
    {
        var code = CreateRoom();

        var outcome = _rooms.JoinRoom("c2", $" {code} ", "小華");

        Assert.Equal(["c1", "c2"], outcome.Updates.Select(u => u.ConnectionId));
        Assert.All(outcome.Updates, u => Assert.Equal(2, u.State.Players.Count));
        Assert.Equal(outcome.Result.PlayerId, outcome.Updates[1].State.SelfPlayerId);
    }

    [Fact]
    public void CreateRoom_fails_cleanly_when_every_code_is_taken()
    {
        _options.MaxRooms = int.MaxValue;
        var codes = Enumerable.Range(0, 10_000).Select(i => CreateRoom($"c{i}")).ToHashSet();

        Assert.Equal(10_000, codes.Count);
        AssertError(GameErrorCode.NoRoomAvailable, () => _rooms.CreateRoom("extra", "小華", "ip"));

        // 有房間關閉後，房號可以再次使用。
        _rooms.LeaveRoom("c0");
        Assert.Contains(CreateRoom("extra"), codes);
    }

    [Fact]
    public async Task Concurrent_creations_never_exceed_room_limit()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 200).Select(i => Task.Run(() =>
        {
            try
            {
                _rooms.CreateRoom($"c{i}", "玩家", $"ip{i}");
                return (GameErrorCode?)null;
            }
            catch (GameException ex)
            {
                return ex.Code;
            }
        })));

        Assert.Equal(20, results.Count(r => r is null));
        Assert.All(results.Where(r => r is not null), r => Assert.Equal(GameErrorCode.NoRoomAvailable, r));
    }

    [Fact]
    public async Task One_ip_cannot_hold_more_than_its_share_of_rooms()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(i => Task.Run(() =>
        {
            try
            {
                _rooms.CreateRoom($"c{i}", "玩家", "attacker");
                return (Connection: $"c{i}", Error: (GameErrorCode?)null);
            }
            catch (GameException ex)
            {
                return (Connection: $"c{i}", Error: ex.Code);
            }
        })));

        var created = results.Where(r => r.Error is null).ToList();
        Assert.Equal(3, created.Count);
        Assert.All(results.Except(created), r => Assert.Equal(GameErrorCode.TooManyOpenRooms, r.Error));

        _rooms.CreateRoom("other", "玩家", "someone-else");
        _rooms.LeaveRoom(created[0].Connection);
        _rooms.CreateRoom("again", "玩家", "attacker");
    }

    [Fact]
    public void Rejoin_does_not_reveal_whether_a_room_exists()
    {
        var code = CreateRoom();

        AssertError(GameErrorCode.SessionNotFound, () => _rooms.RejoinRoom("c2", code, "wrong"));
        AssertError(GameErrorCode.SessionNotFound, () => _rooms.RejoinRoom("c2", "ABCD", "wrong"));
    }

    [Fact]
    public void Closing_a_room_frees_a_slot()
    {
        _options.MaxRooms = 1;
        CreateRoom("c1");
        AssertError(GameErrorCode.NoRoomAvailable, () => _rooms.CreateRoom("c2", "小華", "ip"));

        _rooms.LeaveRoom("c1");
        CreateRoom("c2");
    }

    [Fact]
    public void Idle_room_is_closed_and_its_players_can_start_over()
    {
        var code = CreateRoom("c1");
        var guest = _rooms.JoinRoom("c2", code, "小華").Result;
        var offline = _rooms.JoinRoom("c3", code, "小美").Result;
        _rooms.Disconnect("c3");

        _time.Advance(_options.RoomIdleTimeout - TimeSpan.FromSeconds(1));
        Assert.Empty(_rooms.CloseIdleRooms());

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["c1", "c2"], _rooms.CloseIdleRooms().Order());

        Assert.Empty(_rooms.CloseIdleRooms());
        AssertError(GameErrorCode.NotInRoom, () => _rooms.StartGame("c1"));
        AssertError(GameErrorCode.SessionNotFound, () => _rooms.RejoinRoom("c4", code, offline.SessionToken));
        AssertError(GameErrorCode.SessionNotFound, () => _rooms.RejoinRoom("c5", code, guest.SessionToken));
        CreateRoom("c1");
    }

    [Fact]
    public void Player_actions_keep_a_room_alive_but_automatic_skips_do_not()
    {
        PlayWithTimeLimit(30);
        _time.Advance(TimeSpan.FromMinutes(29));
        _rooms.AdvanceTimedOutRooms();
        _rooms.GuessName("c2", "猜錯");

        _time.Advance(TimeSpan.FromMinutes(29));
        Assert.NotEmpty(_rooms.AdvanceTimedOutRooms());
        Assert.Empty(_rooms.CloseIdleRooms());

        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.NotEmpty(_rooms.AdvanceTimedOutRooms());
        Assert.Equal(3, _rooms.CloseIdleRooms().Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("1234567890123")]
    public void Invalid_nickname_is_rejected(string? nickname) =>
        AssertError(GameErrorCode.InvalidNickname, () => _rooms.CreateRoom("c1", nickname, "ip"));

    [Fact]
    public void JoinRoom_rejects_invalid_requests()
    {
        _options.MaxPlayers = 2;
        var code = CreateRoom(nickname: "Amy");

        AssertError(GameErrorCode.RoomNotFound, () => _rooms.JoinRoom("c2", null, "小華"));
        AssertError(GameErrorCode.RoomNotFound, () => _rooms.JoinRoom("c2", "ABCD", "小華"));
        AssertError(GameErrorCode.NicknameTaken, () => _rooms.JoinRoom("c2", code, "AMY"));
        AssertError(GameErrorCode.AlreadyInRoom, () => _rooms.JoinRoom("c1", code, "小華"));

        _rooms.JoinRoom("c2", code, "小華");
        AssertError(GameErrorCode.RoomFull, () => _rooms.JoinRoom("c3", code, "小美"));
    }

    [Fact]
    public void StartGame_requires_host_and_enough_connected_players()
    {
        var code = CreateRoom();
        AssertError(GameErrorCode.NotInRoom, () => _rooms.StartGame("unknown"));
        AssertError(GameErrorCode.NotEnoughPlayers, () => _rooms.StartGame("c1"));

        _rooms.JoinRoom("c2", code, "小華");
        AssertError(GameErrorCode.NotHost, () => _rooms.StartGame("c2"));

        var token = _rooms.JoinRoom("c3", code, "小美").Result.SessionToken;
        _rooms.Disconnect("c2");
        _rooms.Disconnect("c3");
        AssertError(GameErrorCode.NotEnoughPlayers, () => _rooms.StartGame("c1"));

        _rooms.RejoinRoom("c4", code, token);
        Assert.All(_rooms.StartGame("c1"), u => Assert.Equal(GamePhase.Submitting, u.State.Phase));
        AssertError(GameErrorCode.GameAlreadyStarted, () => _rooms.StartGame("c1"));
        AssertError(GameErrorCode.GameAlreadyStarted, () => _rooms.JoinRoom("c5", code, "小強"));
    }

    [Fact]
    public void Disconnected_player_keeps_seat_and_can_rejoin_within_grace_period()
    {
        var code = CreateRoom();
        var joined = _rooms.JoinRoom("c2", code, "小華").Result;

        var update = Assert.Single(_rooms.Disconnect("c2"));
        Assert.Equal("c1", update.ConnectionId);
        Assert.False(update.State.Players[1].IsConnected);

        _time.Advance(_options.DisconnectGracePeriod - TimeSpan.FromSeconds(1));
        Assert.Empty(_rooms.RemoveExpiredPlayers());

        AssertError(GameErrorCode.SessionNotFound, () => _rooms.RejoinRoom("c3", code, null));
        AssertError(GameErrorCode.SessionNotFound, () => _rooms.RejoinRoom("c3", code, joined.PlayerId));

        var rejoined = _rooms.RejoinRoom("c3", code, joined.SessionToken);
        Assert.Equal(joined.PlayerId, rejoined.Result.PlayerId);

        _time.Advance(_options.DisconnectGracePeriod);
        Assert.Empty(_rooms.RemoveExpiredPlayers());
    }

    [Fact]
    public void Expired_host_is_removed_and_host_passes_to_connected_player()
    {
        var host = _rooms.CreateRoom("c1", "小明", "ip").Result;
        _rooms.JoinRoom("c2", host.RoomCode, "小華");
        var third = _rooms.JoinRoom("c3", host.RoomCode, "小美").Result;
        _rooms.Disconnect("c1");
        _time.Advance(TimeSpan.FromSeconds(1));
        _rooms.Disconnect("c2");
        _time.Advance(_options.DisconnectGracePeriod - TimeSpan.FromSeconds(1));

        var state = Assert.Single(_rooms.RemoveExpiredPlayers()).State;

        Assert.Equal(2, state.Players.Count);
        Assert.Equal(third.PlayerId, state.HostPlayerId);
        AssertError(GameErrorCode.SessionNotFound,
            () => _rooms.RejoinRoom("c4", host.RoomCode, host.SessionToken));
    }

    [Fact]
    public void Room_closes_when_last_player_leaves_or_expires()
    {
        var left = CreateRoom("c1");
        Assert.Empty(_rooms.LeaveRoom("c1"));
        AssertError(GameErrorCode.RoomNotFound, () => _rooms.JoinRoom("c2", left, "小華"));

        var expired = CreateRoom("c1");
        _rooms.Disconnect("c1");
        _time.Advance(_options.DisconnectGracePeriod);
        _rooms.RemoveExpiredPlayers();
        AssertError(GameErrorCode.RoomNotFound, () => _rooms.JoinRoom("c2", expired, "小華"));
    }

    [Fact]
    public void Rejoin_replaces_live_connection_and_ignores_its_later_disconnect()
    {
        var host = _rooms.CreateRoom("c1", "小明", "ip").Result;

        var outcome = _rooms.RejoinRoom("c2", host.RoomCode, host.SessionToken);

        Assert.Equal("c1", outcome.ReplacedConnectionId);
        Assert.Equal("c2", Assert.Single(outcome.Updates).ConnectionId);
        Assert.Empty(_rooms.Disconnect("c1"));
        AssertError(GameErrorCode.NotInRoom, () => _rooms.LeaveRoom("c1"));
    }

    [Fact]
    public void Submitting_returns_to_lobby_when_too_few_players_remain()
    {
        var code = CreateRoom();
        _rooms.JoinRoom("c2", code, "小華");
        _rooms.StartGame("c1");

        var state = Assert.Single(_rooms.LeaveRoom("c1")).State;

        Assert.Equal(GamePhase.Lobby, state.Phase);
        Assert.Equal(state.SelfPlayerId, state.HostPlayerId);
    }

    private string StartWithThreePlayers()
    {
        var code = CreateRoom("c1", "甲");
        _rooms.JoinRoom("c2", code, "乙");
        _rooms.JoinRoom("c3", code, "丙");
        _rooms.StartGame("c1");
        return code;
    }

    [Fact]
    public void SubmitName_validates_phase_content_and_single_submission()
    {
        var code = CreateRoom();
        _rooms.JoinRoom("c2", code, "小華");
        AssertError(GameErrorCode.NotSubmitting, () => _rooms.SubmitName("c1", "孔子"));

        _rooms.StartGame("c1");
        AssertError(GameErrorCode.InvalidName, () => _rooms.SubmitName("c1", "  "));
        AssertError(GameErrorCode.InvalidName,
            () => _rooms.SubmitName("c1", new string('字', _options.MaxNameLength + 1)));

        _rooms.SubmitName("c1", "孔子");
        AssertError(GameErrorCode.AlreadySubmitted, () => _rooms.SubmitName("c1", "孟子"));
    }

    [Fact]
    public void Names_stay_hidden_until_everyone_submitted_then_are_assigned()
    {
        StartWithThreePlayers();
        _rooms.SubmitName("c1", " 孔子 ");

        foreach (var (_, state) in _rooms.SubmitName("c2", "孟子"))
        {
            Assert.Equal(GamePhase.Submitting, state.Phase);
            Assert.Equal([true, true, false], state.Players.Select(p => p.HasSubmitted));
            Assert.All(state.Players, p => Assert.Null(p.AssignedName));
        }

        var submitted = new[] { "孔子", "孟子", "老子" };
        var updates = _rooms.SubmitName("c3", "老子");
        Assert.Equal(3, updates.Count);
        foreach (var (_, state) in updates)
        {
            Assert.Equal(GamePhase.Playing, state.Phase);
            Assert.Equal(state.Players[0].Id, state.CurrentPlayerId);
            for (var i = 0; i < 3; i++)
            {
                var player = state.Players[i];
                if (player.Id == state.SelfPlayerId)
                {
                    Assert.Null(player.AssignedName);
                }
                else
                {
                    Assert.Contains(player.AssignedName, submitted);
                    Assert.NotEqual(submitted[i], player.AssignedName);
                }
            }
        }
    }

    [Fact]
    public void Round_starts_when_the_only_player_without_a_name_leaves()
    {
        StartWithThreePlayers();
        _rooms.SubmitName("c1", "孔子");
        _rooms.SubmitName("c2", "孟子");

        var updates = _rooms.LeaveRoom("c3");

        Assert.Equal(2, updates.Count);
        Assert.All(updates, u => Assert.Equal(GamePhase.Playing, u.State.Phase));
    }

    [Fact]
    public void Players_expiring_together_do_not_start_a_round_midway()
    {
        StartWithThreePlayers();
        _rooms.SubmitName("c1", "孔子");
        _rooms.SubmitName("c3", "老子");
        _rooms.Disconnect("c2");
        _rooms.Disconnect("c3");
        _time.Advance(_options.DisconnectGracePeriod);

        var state = Assert.Single(_rooms.RemoveExpiredPlayers()).State;

        Assert.Equal(GamePhase.Lobby, state.Phase);
        Assert.False(Assert.Single(state.Players).HasSubmitted);
    }

    [Fact]
    public void Leaving_while_playing_passes_the_turn_and_ends_round_with_one_left()
    {
        StartWithThreePlayers();
        _rooms.SubmitName("c1", "孔子");
        _rooms.SubmitName("c2", "孟子");
        _rooms.SubmitName("c3", "老子");

        var state = _rooms.LeaveRoom("c1")[0].State;
        Assert.Equal(GamePhase.Playing, state.Phase);
        Assert.Equal("乙", state.Players.Single(p => p.Id == state.CurrentPlayerId).Nickname);

        state = Assert.Single(_rooms.LeaveRoom("c2")).State;
        Assert.Equal(GamePhase.RoundOver, state.Phase);
        Assert.Null(state.CurrentPlayerId);
        Assert.NotNull(Assert.Single(state.Players).AssignedName);
    }

    /// <summary>甲、乙、丙（c1、c2、c3）進入 Playing，由甲先行動。</summary>
    private void PlayWithThreePlayers()
    {
        StartWithThreePlayers();
        _rooms.SubmitName("c1", "孔子");
        _rooms.SubmitName("c2", "孟子");
        _rooms.SubmitName("c3", "老子");
    }

    private static string? CurrentNickname(RoomStateDto state) =>
        state.Players.SingleOrDefault(p => p.Id == state.CurrentPlayerId)?.Nickname;

    private static int QuestionId(IReadOnlyList<PlayerUpdate> updates) =>
        updates[0].State.CurrentQuestion!.Id;

    [Fact]
    public void Question_hides_tally_until_all_voted_then_goes_to_history_and_passes_turn()
    {
        PlayWithThreePlayers();
        var asked = _rooms.AskQuestion("c1", "  我是男生嗎？ ");
        var id = QuestionId(asked);
        Assert.Equal("我是男生嗎？", asked[0].State.CurrentQuestion!.Text);

        var partial = _rooms.SubmitVote("c2", id, VoteAnswer.Yes)[0].State;
        Assert.Equal([partial.Players[1].Id], partial.CurrentQuestion!.VotedPlayerIds);
        Assert.Empty(partial.History);
        Assert.Equal("甲", CurrentNickname(partial));

        var done = _rooms.SubmitVote("c3", id, VoteAnswer.No);
        Assert.Equal(3, done.Count);
        Assert.All(done, u =>
        {
            Assert.Null(u.State.CurrentQuestion);
            Assert.Equal("乙", CurrentNickname(u.State));
            Assert.Equal(
                new TurnResultDto(TurnKind.Ask, u.State.Players[0].Id, "甲", "我是男生嗎？", 1, 1, 0, null),
                Assert.Single(u.State.History));
        });
    }

    [Fact]
    public void Turn_cycles_back_to_first_player_and_history_keeps_order()
    {
        PlayWithThreePlayers();
        string[] connections = ["c1", "c2", "c3"];
        IReadOnlyList<PlayerUpdate> updates = [];
        foreach (var asker in connections)
        {
            var id = QuestionId(_rooms.AskQuestion(asker, $"問題 {asker}"));
            foreach (var voter in connections.Where(c => c != asker))
            {
                updates = _rooms.SubmitVote(voter, id, VoteAnswer.Yes);
            }
        }

        var state = updates[0].State;
        Assert.Equal("甲", CurrentNickname(state));
        Assert.Equal(["問題 c1", "問題 c2", "問題 c3"], state.History.Select(h => h.Text));
    }

    [Fact]
    public void AskQuestion_and_SubmitVote_reject_invalid_requests()
    {
        StartWithThreePlayers();
        AssertError(GameErrorCode.NotPlaying, () => _rooms.AskQuestion("c1", "問題"));
        _rooms.SubmitName("c1", "孔子");
        _rooms.SubmitName("c2", "孟子");
        _rooms.SubmitName("c3", "老子");

        AssertError(GameErrorCode.NotYourTurn, () => _rooms.AskQuestion("c2", "問題"));
        AssertError(GameErrorCode.InvalidQuestion, () => _rooms.AskQuestion("c1", " "));
        AssertError(GameErrorCode.InvalidQuestion,
            () => _rooms.AskQuestion("c1", new string('問', _options.MaxQuestionLength + 1)));
        AssertError(GameErrorCode.QuestionClosed, () => _rooms.SubmitVote("c2", 1, VoteAnswer.Yes));

        var id = QuestionId(_rooms.AskQuestion("c1", "問題"));
        AssertError(GameErrorCode.QuestionPending, () => _rooms.AskQuestion("c1", "再問"));
        AssertError(GameErrorCode.CannotVoteOwnQuestion, () => _rooms.SubmitVote("c1", id, VoteAnswer.Yes));
        _rooms.SubmitVote("c2", id, VoteAnswer.Yes);
        AssertError(GameErrorCode.AlreadyVoted, () => _rooms.SubmitVote("c2", id, VoteAnswer.No));
    }

    [Fact]
    public void Unclear_answers_are_counted_separately()
    {
        PlayWithThreePlayers();
        var id = QuestionId(_rooms.AskQuestion("c1", "我是政治人物嗎？"));

        _rooms.SubmitVote("c2", id, VoteAnswer.Unclear);
        var result = Assert.Single(_rooms.SubmitVote("c3", id, VoteAnswer.Yes)[0].State.History);

        Assert.Equal((1, 0, 1), (result.YesCount, result.NoCount, result.UnclearCount));
    }

    [Fact]
    public void Undefined_vote_answer_is_rejected_and_does_not_count_as_voted()
    {
        PlayWithThreePlayers();
        var id = QuestionId(_rooms.AskQuestion("c1", "問題"));

        AssertError(GameErrorCode.InvalidVote, () => _rooms.SubmitVote("c2", id, (VoteAnswer)99));

        var state = _rooms.SubmitVote("c2", id, VoteAnswer.No)[0].State;
        Assert.Single(state.CurrentQuestion!.VotedPlayerIds);
    }

    [Fact]
    public void Question_waits_for_disconnected_voter_then_completes_when_they_are_removed()
    {
        PlayWithThreePlayers();
        var id = QuestionId(_rooms.AskQuestion("c1", "問題"));
        _rooms.Disconnect("c3");

        Assert.NotNull(_rooms.SubmitVote("c2", id, VoteAnswer.Yes)[0].State.CurrentQuestion);

        _time.Advance(_options.DisconnectGracePeriod);
        var state = _rooms.RemoveExpiredPlayers()[0].State;
        Assert.Null(state.CurrentQuestion);
        Assert.Equal(1, Assert.Single(state.History).YesCount);
        Assert.Equal("乙", CurrentNickname(state));
    }

    [Fact]
    public void Question_is_dropped_when_asker_leaves_and_late_vote_does_not_hit_next_question()
    {
        PlayWithThreePlayers();
        var oldId = QuestionId(_rooms.AskQuestion("c1", "舊問題"));

        var state = _rooms.LeaveRoom("c1")[0].State;
        Assert.Null(state.CurrentQuestion);
        Assert.Empty(state.History);
        Assert.Equal("乙", CurrentNickname(state));

        _rooms.AskQuestion("c2", "新問題");
        AssertError(GameErrorCode.QuestionClosed, () => _rooms.SubmitVote("c3", oldId, VoteAnswer.Yes));
    }

    [Fact]
    public void Round_over_clears_pending_question()
    {
        PlayWithThreePlayers();
        _rooms.AskQuestion("c1", "問題");
        _rooms.LeaveRoom("c2");

        var state = Assert.Single(_rooms.LeaveRoom("c3")).State;

        Assert.Equal(GamePhase.RoundOver, state.Phase);
        Assert.Null(state.CurrentQuestion);
    }

    /// <summary>從其他玩家的視角查出每位玩家（依加入順序）被分配到的題目。</summary>
    private static string[] AssignedNames(IReadOnlyList<PlayerUpdate> updates) =>
        [.. updates[0].State.Players.Select((_, i) =>
            updates.Select(u => u.State.Players[i].AssignedName).First(n => n is not null)!)];

    private string[] PlayWithThreePlayersAndPeek()
    {
        StartWithThreePlayers();
        _rooms.SubmitName("c1", "Alpha");
        _rooms.SubmitName("c2", "Beta");
        return AssignedNames(_rooms.SubmitName("c3", "Gamma"));
    }

    private void PlayWithTimeLimit(int? seconds, int? voteSeconds = null)
    {
        var code = CreateRoom("c1", "甲");
        _rooms.JoinRoom("c2", code, "乙");
        _rooms.JoinRoom("c3", code, "丙");
        _rooms.SetTurnTimeLimit("c1", seconds);
        _rooms.SetVoteTimeLimit("c1", voteSeconds);
        _rooms.StartGame("c1");
        _rooms.SubmitName("c1", "孔子");
        _rooms.SubmitName("c2", "孟子");
        _rooms.SubmitName("c3", "老子");
    }

    [Fact]
    public void SetTurnTimeLimit_accepts_only_listed_options_from_host_in_lobby()
    {
        var code = CreateRoom();
        _rooms.JoinRoom("c2", code, "小華");

        foreach (var seconds in new int?[] { 30, 60, 90, null })
        {
            Assert.All(_rooms.SetTurnTimeLimit("c1", seconds),
                u => Assert.Equal(seconds, u.State.TurnTimeLimitSeconds));
        }
        foreach (var seconds in new[] { 0, -30, 45, int.MaxValue })
        {
            AssertError(GameErrorCode.InvalidTimeLimit, () => _rooms.SetTurnTimeLimit("c1", seconds));
        }
        AssertError(GameErrorCode.NotHost, () => _rooms.SetTurnTimeLimit("c2", 30));

        _rooms.StartGame("c1");
        AssertError(GameErrorCode.GameAlreadyStarted, () => _rooms.SetTurnTimeLimit("c1", 30));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(90)]
    public void Turn_is_skipped_exactly_when_time_runs_out(int seconds)
    {
        PlayWithTimeLimit(seconds);
        _time.Advance(TimeSpan.FromSeconds(seconds - 1));
        Assert.Empty(_rooms.AdvanceTimedOutRooms());

        _time.Advance(TimeSpan.FromSeconds(1));
        var updates = _rooms.AdvanceTimedOutRooms();

        Assert.Equal(3, updates.Count);
        Assert.All(updates, u =>
        {
            Assert.Equal("乙", CurrentNickname(u.State));
            Assert.Equal(seconds * 1000, u.State.RemainingMs);
            Assert.Equal((TurnKind.Timeout, "甲"),
                (Assert.Single(u.State.History).Kind, u.State.History[0].PlayerNickname));
        });
        AssertError(GameErrorCode.NotYourTurn, () => _rooms.GuessName("c1", "孔子"));
        Assert.Empty(_rooms.AdvanceTimedOutRooms());
    }

    [Fact]
    public void Turns_never_expire_without_a_limit()
    {
        PlayWithTimeLimit(null);
        _time.Advance(TimeSpan.FromDays(1));

        Assert.Empty(_rooms.AdvanceTimedOutRooms());
        Assert.Null(_rooms.AskQuestion("c1", "問題")[0].State.RemainingMs);
    }

    [Fact]
    public void Turn_limit_does_not_apply_to_voting_and_restarts_for_the_next_player()
    {
        PlayWithTimeLimit(30);
        _time.Advance(TimeSpan.FromSeconds(20));
        var asked = _rooms.AskQuestion("c1", "問題");
        Assert.Null(asked[0].State.RemainingMs);

        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Empty(_rooms.AdvanceTimedOutRooms());

        _rooms.SubmitVote("c2", QuestionId(asked), VoteAnswer.Yes);
        var state = _rooms.SubmitVote("c3", QuestionId(asked), VoteAnswer.Yes)[0].State;
        Assert.Equal(("乙", 30_000), (CurrentNickname(state), state.RemainingMs));
    }

    [Fact]
    public void SetVoteTimeLimit_has_its_own_options_and_defaults_to_unlimited()
    {
        Assert.Null(_rooms.CreateRoom("c1", "小明", "ip").Updates[0].State.VoteTimeLimitSeconds);

        foreach (var seconds in new int?[] { 15, 30, 60, null })
        {
            var state = _rooms.SetVoteTimeLimit("c1", seconds)[0].State;
            Assert.Equal((null, seconds), (state.TurnTimeLimitSeconds, state.VoteTimeLimitSeconds));
        }
        AssertError(GameErrorCode.InvalidTimeLimit, () => _rooms.SetVoteTimeLimit("c1", 90));
        AssertError(GameErrorCode.InvalidTimeLimit, () => _rooms.SetTurnTimeLimit("c1", 15));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(60)]
    public void Expired_vote_is_settled_with_the_votes_received(int seconds)
    {
        PlayWithTimeLimit(90, seconds);
        var asked = _rooms.AskQuestion("c1", "問題");
        Assert.Equal(seconds * 1000, asked[0].State.RemainingMs);

        _time.Advance(TimeSpan.FromSeconds(seconds - 1));
        // 有人投票不會重新計時。
        Assert.Equal(1000, _rooms.SubmitVote("c2", QuestionId(asked), VoteAnswer.Yes)[0].State.RemainingMs);
        Assert.Empty(_rooms.AdvanceTimedOutRooms());

        _time.Advance(TimeSpan.FromSeconds(1));
        var state = _rooms.AdvanceTimedOutRooms()[0].State;

        var result = Assert.Single(state.History);
        Assert.Equal((TurnKind.Ask, 1, 0), (result.Kind, result.YesCount, result.NoCount));
        Assert.Null(state.CurrentQuestion);
        Assert.Equal(("乙", 90_000), (CurrentNickname(state), state.RemainingMs));
        AssertError(GameErrorCode.QuestionClosed, () => _rooms.SubmitVote("c3", QuestionId(asked), VoteAnswer.Yes));
    }

    [Fact]
    public void Vote_limit_works_without_a_turn_limit_even_if_nobody_votes()
    {
        PlayWithTimeLimit(null, 15);
        _time.Advance(TimeSpan.FromHours(1));
        Assert.Empty(_rooms.AdvanceTimedOutRooms());

        _rooms.AskQuestion("c1", "問題");
        _time.Advance(TimeSpan.FromSeconds(15));
        var state = _rooms.AdvanceTimedOutRooms()[0].State;

        Assert.Equal((0, 0), (state.History[0].YesCount, state.History[0].NoCount));
        Assert.Equal(("乙", null), (CurrentNickname(state), state.RemainingMs));
    }

    [Fact]
    public void Asker_leaving_during_vote_starts_a_fresh_turn_timer()
    {
        PlayWithTimeLimit(60, 15);
        _rooms.AskQuestion("c1", "問題");
        _time.Advance(TimeSpan.FromSeconds(10));

        var state = _rooms.LeaveRoom("c1")[0].State;

        Assert.Null(state.CurrentQuestion);
        Assert.Equal(("乙", 60_000), (CurrentNickname(state), state.RemainingMs));
    }

    [Fact]
    public void Reconnecting_player_receives_the_current_remaining_time()
    {
        var host = _rooms.CreateRoom("c1", "甲", "ip").Result;
        _rooms.JoinRoom("c2", host.RoomCode, "乙");
        _rooms.SetTurnTimeLimit("c1", 30);
        _rooms.StartGame("c1");
        _rooms.SubmitName("c1", "孔子");
        _rooms.SubmitName("c2", "孟子");

        _rooms.Disconnect("c1");
        _time.Advance(TimeSpan.FromSeconds(12));
        var state = _rooms.RejoinRoom("c3", host.RoomCode, host.SessionToken).Updates[0].State;

        Assert.Equal(18_000, state.RemainingMs);
    }

    [Fact]
    public void Other_players_leaving_keeps_the_timer_but_current_player_leaving_resets_it()
    {
        var code = CreateRoom("c1", "甲");
        foreach (var i in new[] { 2, 3, 4 })
        {
            _rooms.JoinRoom($"c{i}", code, $"玩家{i}");
        }
        _rooms.SetTurnTimeLimit("c1", 30);
        _rooms.StartGame("c1");
        foreach (var i in new[] { 1, 2, 3, 4 })
        {
            _rooms.SubmitName($"c{i}", $"題目{i}");
        }
        _time.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(20_000, _rooms.LeaveRoom("c4")[0].State.RemainingMs);

        var state = _rooms.LeaveRoom("c1")[0].State;
        Assert.Equal(("玩家2", 30_000), (CurrentNickname(state), state.RemainingMs));
    }

    [Fact]
    public void Idle_room_keeps_only_one_round_of_timeouts_in_history()
    {
        PlayWithTimeLimit(30);
        _rooms.GuessName("c1", "猜錯");

        IReadOnlyList<PlayerUpdate> updates = [];
        for (var i = 0; i < 20; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(30));
            updates = _rooms.AdvanceTimedOutRooms();
        }

        Assert.Equal(
            [TurnKind.Guess, TurnKind.Timeout, TurnKind.Timeout, TurnKind.Timeout],
            updates[0].State.History.Select(h => h.Kind));
    }

    [Fact]
    public void Timer_stops_at_round_over_and_limit_is_kept_for_the_next_round()
    {
        PlayWithTimeLimit(60);
        _rooms.LeaveRoom("c3");
        var over = Assert.Single(_rooms.LeaveRoom("c2")).State;
        Assert.Equal(GamePhase.RoundOver, over.Phase);
        Assert.Null(over.RemainingMs);
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Empty(_rooms.AdvanceTimedOutRooms());

        Assert.Equal(60, _rooms.PlayAgain("c1")[0].State.TurnTimeLimitSeconds);
    }

    [Fact]
    public void Wrong_guess_is_recorded_and_passes_turn_without_revealing_name()
    {
        PlayWithThreePlayersAndPeek();

        var state = _rooms.GuessName("c1", " 不是這個 ")[0].State;

        Assert.Equal("乙", CurrentNickname(state));
        Assert.Equal(
            new TurnResultDto(TurnKind.Guess, state.SelfPlayerId, "甲", "不是這個", null, null, null, false),
            Assert.Single(state.History));
        Assert.False(state.Players[0].IsFinished);
        Assert.Null(state.Players[0].Rank);
        Assert.Null(state.Players[0].AssignedName);
    }

    [Fact]
    public void Correct_guesses_are_ranked_in_order_and_round_ends_with_one_player_left()
    {
        var names = PlayWithThreePlayersAndPeek();

        // 不分大小寫，並忽略空格與標點符號。
        var first = _rooms.GuessName("c1", $"  {string.Join(" ", names[0].ToUpperInvariant().ToCharArray())}！ ");
        var own = first[0].State;
        Assert.Equal(GamePhase.Playing, own.Phase);
        Assert.Equal("乙", CurrentNickname(own));
        Assert.True(own.Players[0].IsFinished);
        Assert.Equal([1, null, null], own.Players.Select(p => p.Rank));
        Assert.Equal(names[0], own.Players[0].AssignedName);
        Assert.Null(first[1].State.Players[1].AssignedName);

        _rooms.GuessName("c2", "錯誤");
        // 甲已完成，乙猜錯後輪到丙。
        var last = _rooms.GuessName("c3", names[2].ToLowerInvariant());

        Assert.All(last, u =>
        {
            Assert.Equal(GamePhase.RoundOver, u.State.Phase);
            Assert.Null(u.State.CurrentPlayerId);
            Assert.Equal([1, 3, 2], u.State.Players.Select(p => p.Rank));
            Assert.Equal([true, false, true], u.State.Players.Select(p => p.IsFinished));
            Assert.Equal(names, u.State.Players.Select(p => p.AssignedName));
            Assert.Equal([true, false, true], u.State.History.Select(h => h.IsCorrect));
        });
    }

    [Fact]
    public void Finished_player_is_skipped_on_later_turns()
    {
        var names = PlayWithThreePlayersAndPeek();
        _rooms.GuessName("c1", names[0]);
        _rooms.GuessName("c2", "錯誤");

        var state = _rooms.GuessName("c3", "錯誤")[0].State;

        Assert.Equal("乙", CurrentNickname(state));
    }

    [Fact]
    public void Ranks_do_not_shift_when_a_finished_player_leaves()
    {
        var code = CreateRoom("c1", "甲");
        foreach (var i in new[] { 2, 3, 4 })
        {
            _rooms.JoinRoom($"c{i}", code, $"玩家{i}");
        }
        _rooms.StartGame("c1");
        IReadOnlyList<PlayerUpdate> updates = [];
        foreach (var i in new[] { 1, 2, 3, 4 })
        {
            updates = _rooms.SubmitName($"c{i}", $"題目{i}");
        }
        var names = AssignedNames(updates);

        Assert.Equal(1, _rooms.GuessName("c1", names[0])[0].State.Players[0].Rank);
        _rooms.LeaveRoom("c1");
        var state = _rooms.GuessName("c2", names[1])[0].State;

        Assert.Equal(2, state.Players[0].Rank);
        Assert.Equal(GamePhase.Playing, state.Phase);
    }

    [Fact]
    public void GuessName_rejects_invalid_requests()
    {
        StartWithThreePlayers();
        AssertError(GameErrorCode.NotPlaying, () => _rooms.GuessName("c1", "孔子"));
        _rooms.SubmitName("c1", "孔子");
        _rooms.SubmitName("c2", "孟子");
        _rooms.SubmitName("c3", "老子");

        AssertError(GameErrorCode.NotYourTurn, () => _rooms.GuessName("c2", "孔子"));
        AssertError(GameErrorCode.InvalidName, () => _rooms.GuessName("c1", "  "));
        _rooms.AskQuestion("c1", "問題");
        AssertError(GameErrorCode.QuestionPending, () => _rooms.GuessName("c1", "孔子"));
    }

    [Fact]
    public void PlayAgain_resets_round_and_allows_new_players_to_join()
    {
        var names = PlayWithThreePlayersAndPeek();
        AssertError(GameErrorCode.NotRoundOver, () => _rooms.PlayAgain("c1"));
        _rooms.GuessName("c1", names[0]);
        _rooms.GuessName("c2", names[1]);
        AssertError(GameErrorCode.NotHost, () => _rooms.PlayAgain("c2"));

        var state = _rooms.PlayAgain("c1")[0].State;

        Assert.Equal(GamePhase.Lobby, state.Phase);
        Assert.Empty(state.History);
        Assert.All(state.Players, p =>
            Assert.Equal((false, false, null, null), (p.HasSubmitted, p.IsFinished, p.Rank, p.AssignedName)));

        // 第二局的名次從頭計算。
        _rooms.JoinRoom("c4", state.RoomCode, "丁");
        _rooms.StartGame("c1");
        IReadOnlyList<PlayerUpdate> updates = [];
        foreach (var c in new[] { "c1", "c2", "c3", "c4" })
        {
            updates = _rooms.SubmitName(c, $"第二局 {c}");
        }
        Assert.Equal(1, _rooms.GuessName("c1", AssignedNames(updates)[0])[0].State.Players[0].Rank);
    }

    [Fact]
    public async Task Concurrent_votes_are_all_counted_once()
    {
        var code = CreateRoom("c0", "玩家0");
        for (var i = 1; i < _options.MaxPlayers; i++)
        {
            _rooms.JoinRoom($"c{i}", code, $"玩家{i}");
        }
        _rooms.StartGame("c0");
        for (var i = 0; i < _options.MaxPlayers; i++)
        {
            _rooms.SubmitName($"c{i}", $"題目{i}");
        }
        var id = QuestionId(_rooms.AskQuestion("c0", "問題"));

        var results = await Task.WhenAll(Enumerable.Range(1, _options.MaxPlayers - 1)
            .Select(i => Task.Run(() => _rooms.SubmitVote($"c{i}", id, i % 3 == 0 ? VoteAnswer.Yes : VoteAnswer.No))));

        var final = Assert.Single(results, r => r[0].State.History.Count == 1)[0].State;
        Assert.Equal((3, 6), (final.History[0].YesCount, final.History[0].NoCount));
        Assert.Equal("玩家1", CurrentNickname(final));
    }

    [Fact]
    public async Task Concurrent_submissions_start_exactly_one_round()
    {
        var code = CreateRoom("c0", "玩家0");
        for (var i = 1; i < _options.MaxPlayers; i++)
        {
            _rooms.JoinRoom($"c{i}", code, $"玩家{i}");
        }
        _rooms.StartGame("c0");

        var results = await Task.WhenAll(Enumerable.Range(0, _options.MaxPlayers)
            .Select(i => Task.Run(() => _rooms.SubmitName($"c{i}", $"題目{i}"))));

        Assert.Single(results, r => r[0].State.Phase == GamePhase.Playing);
    }

    [Fact]
    public async Task Concurrent_joins_never_exceed_capacity()
    {
        var code = CreateRoom("host", "房主");

        var results = await Task.WhenAll(Enumerable.Range(0, 100).Select(i => Task.Run(() =>
        {
            try
            {
                _rooms.JoinRoom($"c{i}", code, $"玩家{i}");
                return (GameErrorCode?)null;
            }
            catch (GameException ex)
            {
                return ex.Code;
            }
        })));

        Assert.Equal(_options.MaxPlayers - 1, results.Count(r => r is null));
        Assert.All(results.Where(r => r is not null), r => Assert.Equal(GameErrorCode.RoomFull, r));
    }
}
