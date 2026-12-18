using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Server.Contracts;

namespace Server.Tests;

/// <summary>三位玩家透過真正的 SignalR 連線，從建房一路玩到結算。</summary>
public sealed class ThreePlayerGameTests : IAsyncLifetime
{
    private const int A = 0;
    private const int B = 1;
    private const int C = 2;

    // 使用 ASCII，避免 JSON 的 \u 跳脫讓「封包不含題目」的檢查失去意義。
    private static readonly string[] Submitted = ["Secret-Alpha", "Secret-Beta", "Secret-Gamma"];

    private readonly WebApplicationFactory<Program> _factory = new();
    private readonly TestClient[] _clients = new TestClient[3];

    public async Task InitializeAsync()
    {
        for (var i = 0; i < _clients.Length; i++)
        {
            _clients[i] = await TestClient.ConnectAsync(_factory);
        }
    }

    public async Task DisposeAsync()
    {
        foreach (var client in _clients)
        {
            await client.DisposeAsync();
        }
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Full_game_from_lobby_to_final_ranking()
    {
        // 建房與加入
        var room = await _clients[A].JoinAsync("CreateRoom", "Player-A");
        await _clients[B].JoinAsync("JoinRoom", room.RoomCode, "Player-B");
        await _clients[C].JoinAsync("JoinRoom", room.RoomCode, "Player-C");
        var lobby = await EveryoneSeesAsync(s => s.Players.Count == 3);
        var ids = lobby[A].Players.Select(p => p.Id).ToArray();
        Assert.All(lobby, s => Assert.Equal(GamePhase.Lobby, s.Phase));
        Assert.Equal(ids, lobby.Select(s => s.SelfPlayerId));

        // 出題：全員送出前，任何人都看不到任何題目
        await _clients[A].SendAsync("StartGame");
        await EveryoneSeesAsync(s => s.Phase == GamePhase.Submitting);
        await _clients[A].SendAsync("SubmitName", Submitted[A]);
        await _clients[B].SendAsync("SubmitName", Submitted[B]);
        await EveryoneSeesAsync(s => s.Players.Count(p => p.HasSubmitted) == 2);
        Assert.All(_clients.SelectMany(c => c.RawStates), raw => Assert.DoesNotContain("Secret-", raw));
        await _clients[C].SendAsync("SubmitName", Submitted[C]);

        // 錯排：題目剛好分完，且沒有人拿到自己出的
        var playing = await EveryoneSeesAsync(s => s.Phase == GamePhase.Playing);
        // 自己的題目只能從下一位玩家的視角得知。
        var assigned = Enumerable.Range(0, 3)
            .Select(i => playing[(i + 1) % 3].Players[i].AssignedName!)
            .ToArray();
        Assert.Equal(Submitted.Order(), assigned.Order());
        Assert.All(assigned.Zip(Submitted), x => Assert.NotEqual(x.Second, x.First));

        // 資訊遮蔽：看得到另外兩人的題目，只有自己的是 null
        for (var viewer = 0; viewer < 3; viewer++)
        {
            var expected = assigned.Select((name, i) => i == viewer ? null : name);
            Assert.Equal(expected, playing[viewer].Players.Select(p => p.AssignedName));
        }
        AssertNeverReceivedOwnName(assigned, A, B, C);

        // A 提問：投票中不公開票數，全員回答後才寫入歷史並換人
        Assert.All(playing, s => Assert.Equal(ids[A], s.CurrentPlayerId));
        await _clients[A].SendAsync("AskQuestion", "Am I alive?");
        var question = (await EveryoneSeesAsync(s => s.CurrentQuestion is not null))[B].CurrentQuestion!;
        Assert.Equal((ids[A], "Am I alive?"), (question.AskerId, question.Text));

        await _clients[B].SendAsync("SubmitVote", question.Id, VoteAnswer.Yes);
        var partial = await EveryoneSeesAsync(s => s.CurrentQuestion?.VotedPlayerIds.Count == 1);
        Assert.All(partial, s => Assert.Empty(s.History));

        await _clients[C].SendAsync("SubmitVote", question.Id, VoteAnswer.No);
        Assert.All(await EveryoneSeesAsync(s => s.History.Count == 1), s =>
        {
            Assert.Equal(
                new TurnResultDto(TurnKind.Ask, ids[A], "Player-A", "Am I alive?", 1, 1, 0, null),
                s.History[0]);
            Assert.Null(s.CurrentQuestion);
            Assert.Equal(ids[B], s.CurrentPlayerId);
        });

        // B 猜錯：沒有名次，換 C
        await _clients[B].SendAsync("GuessName", "Nobody");
        Assert.All(await EveryoneSeesAsync(s => s.History.Count == 2), s =>
        {
            Assert.False(s.History[1].IsCorrect);
            Assert.Null(s.Players[B].Rank);
            Assert.Equal(ids[C], s.CurrentPlayerId);
        });
        AssertNeverReceivedOwnName(assigned, A, B, C);

        // C 第一個猜中（前後空白、大小寫不影響），從此看得到自己的題目
        await _clients[C].SendAsync("GuessName", $"  {assigned[C].ToUpperInvariant()} ");
        var firstFinish = await EveryoneSeesAsync(s => s.History.Count == 3);
        Assert.All(firstFinish, s =>
        {
            Assert.Equal(GamePhase.Playing, s.Phase);
            Assert.Equal([null, null, 1], s.Players.Select(p => p.Rank));
            Assert.Equal(ids[A], s.CurrentPlayerId);
        });
        Assert.Equal(assigned[C], firstFinish[C].Players[C].AssignedName);
        AssertNeverReceivedOwnName(assigned, A, B);

        // 已完成的 C 仍須投票，投完才會換人
        await _clients[A].SendAsync("AskQuestion", "Am I a singer?");
        question = (await EveryoneSeesAsync(s => s.CurrentQuestion is not null))[C].CurrentQuestion!;
        await _clients[B].SendAsync("SubmitVote", question.Id, VoteAnswer.Yes);
        await EveryoneSeesAsync(s => s.CurrentQuestion?.VotedPlayerIds.Count == 1);
        await _clients[C].SendAsync("SubmitVote", question.Id, VoteAnswer.Yes);
        Assert.All(await EveryoneSeesAsync(s => s.History.Count == 4),
            s => Assert.Equal(ids[B], s.CurrentPlayerId));
        AssertNeverReceivedOwnName(assigned, A, B);

        // B 第二個猜中：只剩 A，立刻結算並公開所有題目與名次
        await _clients[B].SendAsync("GuessName", assigned[B]);
        Assert.All(await EveryoneSeesAsync(s => s.History.Count == 5), s =>
        {
            Assert.Equal(GamePhase.RoundOver, s.Phase);
            Assert.Null(s.CurrentPlayerId);
            Assert.Equal(assigned, s.Players.Select(p => p.AssignedName));
            Assert.Equal([3, 2, 1], s.Players.Select(p => p.Rank));
            Assert.Equal([false, true, true], s.Players.Select(p => p.IsFinished));
        });

        var late = await _clients[A].Connection.InvokeAsync<HubResult>("GuessName", assigned[A]);
        Assert.Equal(GameErrorCode.NotPlaying, late.Error);
    }

    private Task<RoomStateDto[]> EveryoneSeesAsync(Func<RoomStateDto, bool> predicate) =>
        Task.WhenAll(_clients.Select(c => c.WaitForAsync(predicate)));

    /// <summary>檢查這些玩家至今收到的「每一個」原始封包，都不含自己的題目。</summary>
    private void AssertNeverReceivedOwnName(string[] assigned, params int[] players) =>
        Assert.All(players, i => Assert.All(_clients[i].RawStates,
            raw => Assert.DoesNotContain(assigned[i], raw, StringComparison.OrdinalIgnoreCase)));
}
