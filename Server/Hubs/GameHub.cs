using System.Net;
using Microsoft.AspNetCore.SignalR;
using Server.Contracts;
using Server.Game;
using Server.RateLimiting;

namespace Server.Hubs;

public sealed class GameHub(
    RoomManager rooms,
    RoomNotifier notifier,
    RoomCreationLimiter creationLimiter,
    RoomCodeGuard codeGuard) : Hub<IGameClient>
{
    private IPAddress? RemoteIp => Context.GetHttpContext()?.Connection.RemoteIpAddress;

    public Task<HubResult<JoinRoomResult>> CreateRoom(string? nickname) =>
        JoinAsync(() =>
        {
            if (!creationLimiter.TryAcquire(RemoteIp))
            {
                throw new GameException(GameErrorCode.TooManyRoomCreations);
            }
            return rooms.CreateRoom(Context.ConnectionId, nickname, ClientIp.GetPartitionKey(RemoteIp));
        });

    public Task<HubResult<JoinRoomResult>> JoinRoom(string? roomCode, string? nickname) =>
        JoinAsync(() => codeGuard.Join(
            RemoteIp, () => rooms.JoinRoom(Context.ConnectionId, roomCode, nickname)));

    public Task<HubResult<JoinRoomResult>> RejoinRoom(string? roomCode, string? sessionToken) =>
        JoinAsync(() => rooms.RejoinRoom(Context.ConnectionId, roomCode, sessionToken));

    public Task<HubResult> LeaveRoom() =>
        ExecuteAsync(() => rooms.LeaveRoom(Context.ConnectionId));

    public Task<HubResult> SetTurnTimeLimit(int? seconds) =>
        ExecuteAsync(() => rooms.SetTurnTimeLimit(Context.ConnectionId, seconds));

    public Task<HubResult> SetVoteTimeLimit(int? seconds) =>
        ExecuteAsync(() => rooms.SetVoteTimeLimit(Context.ConnectionId, seconds));

    public Task<HubResult> StartGame() =>
        ExecuteAsync(() => rooms.StartGame(Context.ConnectionId));

    public Task<HubResult> SubmitName(string? name) =>
        ExecuteAsync(() => rooms.SubmitName(Context.ConnectionId, name));

    public Task<HubResult> AskQuestion(string? text) =>
        ExecuteAsync(() => rooms.AskQuestion(Context.ConnectionId, text));

    public Task<HubResult> SubmitVote(int questionId, VoteAnswer answer) =>
        ExecuteAsync(() => rooms.SubmitVote(Context.ConnectionId, questionId, answer));

    public Task<HubResult> GuessName(string? name) =>
        ExecuteAsync(() => rooms.GuessName(Context.ConnectionId, name));

    public Task<HubResult> PlayAgain() =>
        ExecuteAsync(() => rooms.PlayAgain(Context.ConnectionId));

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        await notifier.PublishAsync(rooms.Disconnect(Context.ConnectionId));
        await base.OnDisconnectedAsync(exception);
    }

    private async Task<HubResult<JoinRoomResult>> JoinAsync(Func<JoinOutcome> action)
    {
        JoinOutcome outcome;
        try
        {
            outcome = action();
        }
        catch (GameException ex)
        {
            return new HubResult<JoinRoomResult>(null, ex.Code);
        }

        if (outcome.ReplacedConnectionId is { } replaced)
        {
            await notifier.SessionReplacedAsync(replaced);
        }
        await notifier.PublishAsync(outcome.Updates);
        return new HubResult<JoinRoomResult>(outcome.Result, null);
    }

    private async Task<HubResult> ExecuteAsync(Func<IReadOnlyList<PlayerUpdate>> action)
    {
        IReadOnlyList<PlayerUpdate> updates;
        try
        {
            updates = action();
        }
        catch (GameException ex)
        {
            return new HubResult(ex.Code);
        }

        await notifier.PublishAsync(updates);
        return new HubResult(null);
    }
}
