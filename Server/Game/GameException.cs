using Server.Contracts;

namespace Server.Game;

/// <summary>可預期的操作失敗，由 Hub 轉成 <see cref="HubResult"/>。</summary>
public sealed class GameException(GameErrorCode code) : Exception(code.ToString())
{
    public GameErrorCode Code { get; } = code;
}
