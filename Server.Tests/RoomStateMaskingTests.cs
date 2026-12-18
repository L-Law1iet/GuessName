using System.Text.Json;
using Server.Contracts;
using Server.Game;

namespace Server.Tests;

public class RoomStateMaskingTests
{
    private readonly Player _alice = new("Alice", "c1") { SubmittedName = "secret-bob", AssignedName = "secret-alice" };
    private readonly Player _bob = new("Bob", "c2") { SubmittedName = "secret-alice", AssignedName = "secret-bob" };
    private readonly Room _room;

    public RoomStateMaskingTests()
    {
        _room = new Room("ABCD", "ip", _alice, new GameOptions(), TimeProvider.System) { Phase = GamePhase.Playing };
        _room.Players.Add(_bob);
    }

    [Fact]
    public void Own_name_never_appears_in_payload_while_playing()
    {
        foreach (var update in _room.CreateUpdates())
        {
            var self = update.State.SelfPlayerId == _alice.Id ? _alice : _bob;
            var other = self == _alice ? _bob : _alice;
            var json = JsonSerializer.Serialize(update.State);

            Assert.DoesNotContain(self.AssignedName!, json);
            Assert.Contains(other.AssignedName!, json);
            Assert.DoesNotContain(_alice.SessionToken, json);
            Assert.DoesNotContain(_bob.SessionToken, json);
        }
    }

    [Fact]
    public void Own_name_is_revealed_after_finishing()
    {
        _alice.IsFinished = true;

        Assert.Equal("secret-alice", _room.ToDto(_alice.Id).Players[0].AssignedName);
        Assert.Null(_room.ToDto(_bob.Id).Players[1].AssignedName);
    }

    [Fact]
    public void Finished_player_still_votes_but_is_skipped_when_turn_passes()
    {
        // 由 Room 自行開局，讓 CurrentPlayerId 正確設定。
        var players = new[] { "A", "B", "C" }.Select((n, i) => new Player(n, $"c{i}")).ToArray();
        var room = new Room("WXYZ", "ip", players[0], new GameOptions(), TimeProvider.System) { Phase = GamePhase.Submitting };
        room.Players.AddRange(players[1..]);
        Array.ForEach(players, p => room.SubmitName(p, $"name-{p.Nickname}"));
        players[1].IsFinished = true;

        room.Ask(players[0], "問題");
        room.Vote(players[2], VoteAnswer.Yes);
        Assert.NotNull(room.CurrentQuestion);
        room.Vote(players[1], VoteAnswer.No);

        Assert.Null(room.CurrentQuestion);
        Assert.Equal(players[2].Id, room.CurrentPlayerId);
    }

    [Fact]
    public void All_names_are_revealed_when_round_is_over()
    {
        _room.Phase = GamePhase.RoundOver;

        Assert.All(_room.ToDto(_bob.Id).Players, p => Assert.NotNull(p.AssignedName));
    }
}
