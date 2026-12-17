using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Server.Contracts;

namespace Server.Tests;

/// <summary>以真正的 SignalR 連線模擬一位玩家。</summary>
internal sealed class TestClient : IAsyncDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly Channel<RoomStateDto> _states = Channel.CreateUnbounded<RoomStateDto>();
    private readonly TaskCompletionSource _replaced = new();
    private readonly TaskCompletionSource _closed = new();

    public HubConnection Connection { get; }
    /// <summary>收到的原始 JSON，用來確認網路封包沒有外洩。</summary>
    public ConcurrentQueue<string> RawStates { get; } = new();
    public Task Replaced => _replaced.Task;
    public Task Closed => _closed.Task;

    private TestClient(HubConnection connection)
    {
        Connection = connection;
        connection.On<JsonElement>(nameof(IGameClient.RoomStateUpdated), json =>
        {
            RawStates.Enqueue(json.ToString());
            _states.Writer.TryWrite(json.Deserialize<RoomStateDto>(JsonSerializerOptions.Web)!);
        });
        connection.On(nameof(IGameClient.SessionReplaced), () => _replaced.TrySetResult());
        connection.On(nameof(IGameClient.RoomClosed), () => _closed.TrySetResult());
    }

    public static async Task<TestClient> ConnectAsync(
        WebApplicationFactory<Program> factory, string? ip = null)
    {
        var client = new TestClient(new HubConnectionBuilder()
            .WithUrl("http://localhost/gamehub", o =>
            {
                o.Transports = HttpTransportType.LongPolling;
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                if (ip is not null)
                {
                    o.Headers["X-Forwarded-For"] = ip;
                }
            })
            .Build());
        await client.Connection.StartAsync();
        return client;
    }

    public async Task<JoinRoomResult> JoinAsync(string method, params object?[] args)
    {
        var result = await Connection.InvokeCoreAsync<HubResult<JoinRoomResult>>(method, args);
        Assert.Null(result.Error);
        return result.Data!;
    }

    /// <summary>依序讀取推播，直到出現符合條件的狀態。</summary>
    public async Task<RoomStateDto> WaitForAsync(Func<RoomStateDto, bool> predicate)
    {
        using var cts = new CancellationTokenSource(Timeout);
        await foreach (var state in _states.Reader.ReadAllAsync(cts.Token))
        {
            if (predicate(state))
            {
                return state;
            }
        }
        throw new InvalidOperationException("推播已結束");
    }

    /// <summary>呼叫沒有回傳資料的 Hub 方法，並確認成功。</summary>
    public async Task SendAsync(string method, params object?[] args)
    {
        var result = await Connection.InvokeCoreAsync<HubResult>(method, args);
        Assert.Null(result.Error);
    }

    public ValueTask DisposeAsync() => Connection.DisposeAsync();
}
