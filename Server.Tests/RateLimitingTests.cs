using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Server.Contracts;
using Server.RateLimiting;

namespace Server.Tests;

public sealed class RateLimitingTests : IDisposable
{
    // 以 X-Forwarded-For 模擬不同 IP，同時驗證反向代理後方的設定方式。
    private readonly WebApplicationFactory<Program> _factory = new WebApplicationFactory<Program>()
        .WithWebHostBuilder(b => b.UseSetting("ForwardedHeaders_Enabled", "true"));

    public void Dispose() => _factory.Dispose();

    private static async Task<GameErrorCode?> CreateThenLeaveAsync(TestClient client)
    {
        var result = await client.Connection.InvokeAsync<HubResult<JoinRoomResult>>("CreateRoom", "玩家");
        if (result.Error is null)
        {
            await client.SendAsync("LeaveRoom");
        }
        return result.Error;
    }

    [Fact]
    public async Task Room_creation_is_limited_per_ip_across_connections()
    {
        await using var first = await TestClient.ConnectAsync(_factory, "203.0.113.1");
        await using var second = await TestClient.ConnectAsync(_factory, "203.0.113.1");
        await using var other = await TestClient.ConnectAsync(_factory, "203.0.113.2");

        for (var i = 0; i < 5; i++)
        {
            Assert.Null(await CreateThenLeaveAsync(first));
        }

        Assert.Equal(GameErrorCode.TooManyRoomCreations, await CreateThenLeaveAsync(first));
        Assert.Equal(GameErrorCode.TooManyRoomCreations, await CreateThenLeaveAsync(second));
        Assert.Null(await CreateThenLeaveAsync(other));
    }

    [Fact]
    public async Task Guessing_room_codes_locks_out_the_ip_even_for_the_right_code()
    {
        await using var host = await TestClient.ConnectAsync(_factory, "203.0.113.1");
        var room = await host.JoinAsync("CreateRoom", "房主");

        // 分散在多條連線同時嘗試，仍共用同一個 IP 的額度。
        var attackers = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => TestClient.ConnectAsync(_factory, "203.0.113.2")));
        var errors = await Task.WhenAll(Enumerable.Range(0, 30)
            .Select(i => JoinErrorAsync(attackers[i % 5], $"X{i}")));
        Assert.Equal(10, errors.Count(e => e == GameErrorCode.RoomNotFound));
        Assert.Equal(20, errors.Count(e => e == GameErrorCode.TooManyWrongRoomCodes));

        Assert.Equal(GameErrorCode.TooManyWrongRoomCodes, await JoinErrorAsync(attackers[0], room.RoomCode));

        await using var friend = await TestClient.ConnectAsync(_factory, "203.0.113.3");
        Assert.Null(await JoinErrorAsync(friend, room.RoomCode));
        foreach (var attacker in attackers)
        {
            await attacker.DisposeAsync();
        }
    }

    [Fact]
    public async Task Correct_joins_do_not_use_up_wrong_code_allowance()
    {
        await using var host = await TestClient.ConnectAsync(_factory, "203.0.113.1");
        await using var guest = await TestClient.ConnectAsync(_factory, "203.0.113.1");
        var room = await host.JoinAsync("CreateRoom", "房主");

        for (var i = 0; i < 15; i++)
        {
            Assert.Null(await JoinErrorAsync(guest, room.RoomCode));
            await guest.SendAsync("LeaveRoom");
        }
    }

    private static async Task<GameErrorCode?> JoinErrorAsync(TestClient client, string roomCode) =>
        (await client.Connection.InvokeAsync<HubResult<JoinRoomResult>>("JoinRoom", roomCode, "玩家")).Error;

    [Fact]
    public async Task New_connections_are_limited_per_ip_without_affecting_existing_ones()
    {
        using var factory = _factory.WithWebHostBuilder(b => b.UseSetting("RateLimit:ConnectionsPerMinute", "2"));
        await using var first = await TestClient.ConnectAsync(factory, "203.0.113.1");
        await using var second = await TestClient.ConnectAsync(factory, "203.0.113.1");

        var rejected = await Assert.ThrowsAsync<HttpRequestException>(
            () => TestClient.ConnectAsync(factory, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);

        // 既有連線的後續請求（long polling）不受影響，其他 IP 也能連線。
        Assert.Null(await CreateThenLeaveAsync(first));
        await using var other = await TestClient.ConnectAsync(factory, "203.0.113.2");
    }

    [Fact]
    public async Task Idle_room_is_closed_and_everyone_is_notified()
    {
        var time = new ManualTime();
        using var factory = _factory.WithWebHostBuilder(b => b
            .UseSetting("Game:CleanupInterval", "00:00:00.05")
            .ConfigureTestServices(s => s.AddSingleton<TimeProvider>(time)));
        await using var host = await TestClient.ConnectAsync(factory);
        await using var guest = await TestClient.ConnectAsync(factory);
        var room = await host.JoinAsync("CreateRoom", "小明");
        await guest.JoinAsync("JoinRoom", room.RoomCode, "小華");

        time.Advance(TimeSpan.FromMinutes(30));

        await Task.WhenAll(host.Closed, guest.Closed).WaitAsync(TimeSpan.FromSeconds(10));
        await host.JoinAsync("CreateRoom", "小明");
    }

    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2:ffff::1", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:3::1", "2001:db8:1:3::/64")]
    public void Partition_key_groups_addresses_of_one_user(string address, string expected) =>
        Assert.Equal(expected, ClientIp.GetPartitionKey(IPAddress.Parse(address)));
}
