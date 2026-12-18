using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Server.Contracts;

namespace Server.Tests;

public sealed class GameHubTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly WebApplicationFactory<Program> _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Create_join_and_start_reach_every_player()
    {
        await using var host = await TestClient.ConnectAsync(_factory);
        await using var guest = await TestClient.ConnectAsync(_factory);

        var room = await host.JoinAsync("CreateRoom", "小明");
        await guest.JoinAsync("JoinRoom", room.RoomCode, "小華");
        var hostView = await host.WaitForAsync(s => s.Players.Count == 2);
        var guestView = await guest.WaitForAsync(s => s.Players.Count == 2);

        Assert.NotEqual(hostView.SelfPlayerId, guestView.SelfPlayerId);
        Assert.Equal(room.PlayerId, guestView.HostPlayerId);

        var denied = await guest.Connection.InvokeAsync<HubResult>("StartGame");
        Assert.Equal(GameErrorCode.NotHost, denied.Error);

        var started = await host.Connection.InvokeAsync<HubResult>("StartGame");
        Assert.Null(started.Error);
        await host.WaitForAsync(s => s.Phase == GamePhase.Submitting);
        await guest.WaitForAsync(s => s.Phase == GamePhase.Submitting);
    }

    [Fact]
    public async Task Raw_payloads_never_contain_the_receivers_own_name()
    {
        await using var a = await TestClient.ConnectAsync(_factory);
        await using var b = await TestClient.ConnectAsync(_factory);
        await using var c = await TestClient.ConnectAsync(_factory);
        TestClient[] clients = [a, b, c];

        var room = await a.JoinAsync("CreateRoom", "Player-A");
        await b.JoinAsync("JoinRoom", room.RoomCode, "Player-B");
        var seat = await c.JoinAsync("JoinRoom", room.RoomCode, "Player-C");
        Assert.Null((await a.Connection.InvokeAsync<HubResult>("StartGame")).Error);
        for (var i = 0; i < clients.Length; i++)
        {
            var result = await clients[i].Connection.InvokeAsync<HubResult>("SubmitName", $"Secret-{i}");
            Assert.Null(result.Error);
        }

        var views = await Task.WhenAll(clients.Select(x => x.WaitForAsync(s => s.Phase == GamePhase.Playing)));
        // 提問與投票期間的推播也納入檢查。
        Assert.Null((await a.Connection.InvokeAsync<HubResult>("AskQuestion", "我還活著嗎？")).Error);
        var question = (await b.WaitForAsync(s => s.CurrentQuestion is not null)).CurrentQuestion!;
        Assert.Null((await b.Connection.InvokeAsync<HubResult>("SubmitVote", question.Id, VoteAnswer.Yes)).Error);
        // 前端以字串送出回答；未定義的數字要被拒絕，且不算已回答。
        Assert.Equal(GameErrorCode.InvalidVote,
            (await c.Connection.InvokeAsync<HubResult>("SubmitVote", question.Id, 99)).Error);
        Assert.Null((await c.Connection.InvokeAsync<HubResult>("SubmitVote", question.Id, "Unclear")).Error);
        var results = await Task.WhenAll(clients.Select(x => x.WaitForAsync(s => s.History.Count == 1)));
        Assert.All(results, s => Assert.Equal(
            (1, 0, 1), (s.History[0].YesCount, s.History[0].NoCount, s.History[0].UnclearCount)));

        // 自己的題目只能從其他人的視角得知。
        string NameOf(int i) => views[(i + 1) % 3].Players[i].AssignedName!;
        for (var i = 0; i < clients.Length; i++)
        {
            Assert.All(clients[i].RawStates, raw => Assert.DoesNotContain(NameOf(i), raw));
            Assert.Contains(NameOf((i + 1) % 3), clients[i].RawStates.Last());
        }

        // 斷線重連後的封包同樣不得外洩。
        await c.DisposeAsync();
        await using var returned = await TestClient.ConnectAsync(_factory);
        await returned.JoinAsync("RejoinRoom", room.RoomCode, seat.SessionToken);
        await returned.WaitForAsync(s => s.Phase == GamePhase.Playing);
        Assert.All(returned.RawStates, raw => Assert.DoesNotContain(NameOf(2), raw));
    }

    [Fact]
    public async Task Guessing_ends_round_and_only_reveals_own_name_once_allowed()
    {
        await using var a = await TestClient.ConnectAsync(_factory);
        await using var b = await TestClient.ConnectAsync(_factory);
        var room = await a.JoinAsync("CreateRoom", "Player-A");
        await b.JoinAsync("JoinRoom", room.RoomCode, "Player-B");
        await a.Connection.InvokeAsync<HubResult>("StartGame");
        // 兩人局必定交換題目：A 拿到 Secret-B，B 拿到 Secret-A。
        await a.Connection.InvokeAsync<HubResult>("SubmitName", "Secret-A");
        await b.Connection.InvokeAsync<HubResult>("SubmitName", "Secret-B");

        Assert.Null((await a.Connection.InvokeAsync<HubResult>("GuessName", "wrong")).Error);
        await a.WaitForAsync(s => s.History.Count == 1);
        await b.WaitForAsync(s => s.History.Count == 1);
        Assert.All(a.RawStates, raw => Assert.DoesNotContain("Secret-B", raw));
        Assert.All(b.RawStates, raw => Assert.DoesNotContain("Secret-A", raw));

        Assert.Null((await b.Connection.InvokeAsync<HubResult>("GuessName", " secret-a ")).Error);
        foreach (var client in new[] { a, b })
        {
            var over = await client.WaitForAsync(s => s.Phase == GamePhase.RoundOver);
            Assert.Equal(["Secret-B", "Secret-A"], over.Players.Select(p => p.AssignedName));
            Assert.Equal([2, 1], over.Players.Select(p => p.Rank));
        }

        Assert.Null((await a.Connection.InvokeAsync<HubResult>("PlayAgain")).Error);
        await b.WaitForAsync(s => s.Phase == GamePhase.Lobby);
    }

    [Fact]
    public async Task Disconnect_is_broadcast_and_session_can_be_resumed()
    {
        await using var host = await TestClient.ConnectAsync(_factory);
        var room = await host.JoinAsync("CreateRoom", "小明");

        JoinRoomResult seat;
        await using (var guest = await TestClient.ConnectAsync(_factory))
        {
            seat = await guest.JoinAsync("JoinRoom", room.RoomCode, "小華");
        }
        await host.WaitForAsync(s => s.Players.Count == 2 && !s.Players[1].IsConnected);

        await using var returned = await TestClient.ConnectAsync(_factory);
        var resumed = await returned.JoinAsync("RejoinRoom", room.RoomCode, seat.SessionToken);

        Assert.Equal(seat.PlayerId, resumed.PlayerId);
        await host.WaitForAsync(s => s.Players.Count == 2 && s.Players[1].IsConnected);
    }

    [Fact]
    public async Task Player_is_removed_after_grace_period()
    {
        using var factory = _factory.WithWebHostBuilder(b => b
            .UseSetting("Game:DisconnectGracePeriod", "00:00:00.1")
            .UseSetting("Game:CleanupInterval", "00:00:00.05"));
        await using var host = await TestClient.ConnectAsync(factory);
        var room = await host.JoinAsync("CreateRoom", "小明");

        await using (var guest = await TestClient.ConnectAsync(factory))
        {
            await guest.JoinAsync("JoinRoom", room.RoomCode, "小華");
        }

        await host.WaitForAsync(s => s.Players.Count == 2);
        await host.WaitForAsync(s => s.Players.Count == 1);
    }

    [Fact]
    public async Task Expired_turn_is_skipped_and_pushed_to_everyone()
    {
        var time = new ManualTime();
        using var factory = _factory.WithWebHostBuilder(b => b
            .ConfigureTestServices(s => s.AddSingleton<TimeProvider>(time)));
        await using var a = await TestClient.ConnectAsync(factory);
        await using var b = await TestClient.ConnectAsync(factory);
        var room = await a.JoinAsync("CreateRoom", "Player-A");
        await b.JoinAsync("JoinRoom", room.RoomCode, "Player-B");
        await a.SendAsync("SetTurnTimeLimit", 30);
        await a.SendAsync("StartGame");
        await a.SendAsync("SubmitName", "Secret-A");
        await b.SendAsync("SubmitName", "Secret-B");

        time.Advance(TimeSpan.FromSeconds(30));

        foreach (var client in new[] { a, b })
        {
            var state = await client.WaitForAsync(s => s.History.Count == 1);
            Assert.Equal(TurnKind.Timeout, state.History[0].Kind);
            Assert.Equal(state.Players[1].Id, state.CurrentPlayerId);
        }
        Assert.All(a.RawStates, raw => Assert.DoesNotContain("Secret-B", raw));
    }

    [Fact]
    public async Task Old_connection_is_told_when_its_session_is_replaced()
    {
        await using var first = await TestClient.ConnectAsync(_factory);
        await using var second = await TestClient.ConnectAsync(_factory);
        var room = await first.JoinAsync("CreateRoom", "小明");

        await second.JoinAsync("RejoinRoom", room.RoomCode, room.SessionToken);

        await first.Replaced.WaitAsync(Timeout);
    }
}
