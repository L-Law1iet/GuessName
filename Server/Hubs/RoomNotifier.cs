using Microsoft.AspNetCore.SignalR;
using Server.Contracts;
using Server.Game;

namespace Server.Hubs;

/// <summary>逐一推播客製化狀態。刻意不使用 SignalR Group，避免同一份內容送給所有人。</summary>
public sealed class RoomNotifier(IHubContext<GameHub, IGameClient> hub)
{
    public Task PublishAsync(IReadOnlyList<PlayerUpdate> updates) =>
        Task.WhenAll(updates.Select(u => hub.Clients.Client(u.ConnectionId).RoomStateUpdated(u.State)));

    public Task RoomClosedAsync(IReadOnlyList<string> connectionIds) =>
        hub.Clients.Clients(connectionIds).RoomClosed();

    public Task SessionReplacedAsync(string connectionId) =>
        hub.Clients.Client(connectionId).SessionReplaced();
}
