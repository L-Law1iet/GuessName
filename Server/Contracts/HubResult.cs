using System.Text.Json.Serialization;

namespace Server.Contracts;

[JsonConverter(typeof(JsonStringEnumConverter<GameErrorCode>))]
public enum GameErrorCode
{
    InvalidNickname,
    NicknameTaken,
    RoomNotFound,
    RoomFull,
    GameAlreadyStarted,
    AlreadyInRoom,
    NotInRoom,
    SessionNotFound,
    NotHost,
    NotEnoughPlayers,
    NotSubmitting,
    InvalidName,
    AlreadySubmitted,
    NotPlaying,
    NotYourTurn,
    InvalidQuestion,
    QuestionPending,
    QuestionClosed,
    CannotVoteOwnQuestion,
    AlreadyVoted,
    InvalidVote,
    NotRoundOver,
    NoRoomAvailable,
    InvalidTimeLimit,
    TooManyRoomCreations,
    TooManyOpenRooms,
    TooManyWrongRoomCodes,
}

/// <summary>Hub 方法的回傳值；<paramref name="Error"/> 為 null 代表成功。</summary>
public sealed record HubResult(GameErrorCode? Error);

/// <summary>帶資料的 Hub 回傳值；成功時 Data 有值，失敗時 Error 有值。</summary>
public sealed record HubResult<T>(T? Data, GameErrorCode? Error) where T : class;

/// <param name="SessionToken">重新連線用的私密憑證，只會交給玩家本人。</param>
public sealed record JoinRoomResult(string RoomCode, string PlayerId, string SessionToken);
