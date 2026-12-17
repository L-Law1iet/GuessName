namespace Server.Contracts;

/// <summary>後端可以呼叫的前端方法。</summary>
public interface IGameClient
{
    /// <summary>房間有任何變動時推播；內容已針對接收者客製化。</summary>
    Task RoomStateUpdated(RoomStateDto state);

    /// <summary>同一個玩家從另一條連線接手，這條連線不再收到更新。</summary>
    Task SessionReplaced();

    /// <summary>房間因閒置過久而關閉。</summary>
    Task RoomClosed();
}
