using System.Text.Json.Serialization;

namespace Server.Contracts;

[JsonConverter(typeof(JsonStringEnumConverter<GamePhase>))]
public enum GamePhase
{
    /// <summary>等待玩家加入，尚未開始。</summary>
    Lobby,

    /// <summary>出題：每位玩家送出一個人名。</summary>
    Submitting,

    /// <summary>遊玩：輪流提問或猜名字。</summary>
    Playing,

    /// <summary>結算：公開所有題目與名次。</summary>
    RoundOver,
}
