// 對應 Server/Contracts/*.cs。C# 為單一事實來源，修改 DTO 時必須同步更新此檔。

// GamePhase.cs
export type GamePhase = 'Lobby' | 'Submitting' | 'Playing' | 'RoundOver'

// RoomStateDto.cs
export interface RoomStateDto {
  roomCode: string
  /** 同一房間內遞增，用來丟棄較晚送達的舊狀態。 */
  version: number
  phase: GamePhase
  selfPlayerId: string
  hostPlayerId: string
  minPlayers: number
  maxPlayers: number
  /** 每次行動（提問或猜名字）的時限；null 代表不限時。 */
  turnTimeLimitSeconds: number | null
  /** 每題投票的時限；null 代表不限時。 */
  voteTimeLimitSeconds: number | null
  /** 產生這份狀態時，目前的行動或投票剩餘的毫秒數；沒有在計時時為 null。 */
  remainingMs: number | null
  /** 依加入順序排列，也就是回合順序。 */
  players: PlayerDto[]
  currentPlayerId: string | null
  currentQuestion: QuestionDto | null
  /** 本局已結束的回合，由舊到新排列。 */
  history: TurnResultDto[]
}

export interface PlayerDto {
  id: string
  nickname: string
  isConnected: boolean
  hasSubmitted: boolean
  isFinished: boolean
  /** 依猜中順序排定；尚未猜中時為 null，結算時最後一位未猜中者為最後一名。 */
  rank: number | null
  /** 尚未分配時為 null；自己的題目在猜中或該局結束前也一律為 null。 */
  assignedName: string | null
}

export interface QuestionDto {
  /** 投票時須帶回，避免遲到的票誤投到下一題。 */
  id: number
  askerId: string
  text: string
  /** 投票結束前不透露各自的選擇與票數。 */
  votedPlayerIds: string[]
}

// VoteAnswer.cs
/** Unclear：看不懂問題，或不確定答案。 */
export type VoteAnswer = 'Yes' | 'No' | 'Unclear'

// TurnResultDto.cs
export type TurnKind = 'Ask' | 'Guess' | 'Timeout'

export interface TurnResultDto {
  /** Timeout 代表行動時間用完，自動跳過（text 為空字串）。 */
  kind: TurnKind
  playerId: string
  /** 行動當下的暱稱；玩家之後離開房間仍可顯示。 */
  playerNickname: string
  text: string
  /** 僅 Ask 有值；投票逾時未回答的人不計入任何一方。 */
  yesCount: number | null
  /** 僅 Ask 有值。 */
  noCount: number | null
  /** 「不明白」的票數；僅 Ask 有值。 */
  unclearCount: number | null
  /** 僅 Guess 有值。 */
  isCorrect: boolean | null
}

// HubResult.cs
export type GameErrorCode =
  | 'InvalidNickname'
  | 'NicknameTaken'
  | 'RoomNotFound'
  | 'RoomFull'
  | 'GameAlreadyStarted'
  | 'AlreadyInRoom'
  | 'NotInRoom'
  | 'SessionNotFound'
  | 'NotHost'
  | 'NotEnoughPlayers'
  | 'NotSubmitting'
  | 'InvalidName'
  | 'AlreadySubmitted'
  | 'NotPlaying'
  | 'NotYourTurn'
  | 'InvalidQuestion'
  | 'QuestionPending'
  | 'QuestionClosed'
  | 'CannotVoteOwnQuestion'
  | 'AlreadyVoted'
  | 'InvalidVote'
  | 'NotRoundOver'
  | 'NoRoomAvailable'
  | 'InvalidTimeLimit'
  | 'TooManyRoomCreations'
  | 'TooManyOpenRooms'
  | 'TooManyWrongRoomCodes'

/** HubResult：error 為 null 代表成功。 */
export interface HubResult {
  error: GameErrorCode | null
}

/** HubResult<T>：成功時 data 有值，失敗時 error 有值。 */
export type HubDataResult<T> =
  | { data: T; error: null }
  | { data: null; error: GameErrorCode }

export interface JoinRoomResult {
  roomCode: string
  playerId: string
  /** 重新連線用的私密憑證。 */
  sessionToken: string
}

// IGameClient.cs：後端可以呼叫的前端方法
export interface GameClient {
  RoomStateUpdated(state: RoomStateDto): void
  SessionReplaced(): void
  /** 房間因閒置過久而關閉。 */
  RoomClosed(): void
}
