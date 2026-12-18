import {
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr'
import { useCallback, useEffect, useRef, useState } from 'react'
import { clearSession, loadSession, saveSession } from './session'
import type {
  GameClient,
  GameErrorCode,
  HubDataResult,
  HubResult,
  JoinRoomResult,
  RoomStateDto,
  VoteAnswer,
} from './types/contracts'

const ERROR_MESSAGES: Record<GameErrorCode, string> = {
  InvalidNickname: '暱稱需為 1 到 12 個字。',
  NicknameTaken: '房間裡已經有人用這個暱稱，請換一個。',
  RoomNotFound: '找不到這個房間，請確認房號。',
  RoomFull: '房間已經滿了。',
  GameAlreadyStarted: '這個房間的遊戲已經開始了。',
  AlreadyInRoom: '你已經在房間裡了。',
  NotInRoom: '你已經不在這個房間裡了。',
  SessionNotFound: '房間已經關閉，或離線太久座位已釋出，請重新加入。',
  NotHost: '只有房主可以進行這個操作。',
  NotEnoughPlayers: '在線人數不足，還不能開始。',
  NotSubmitting: '現在不是出題階段。',
  InvalidName: '人名需為 1 到 30 個字。',
  AlreadySubmitted: '你已經出過題了。',
  NotPlaying: '遊戲目前不在進行中。',
  NotYourTurn: '還沒輪到你。',
  InvalidQuestion: '問題需為 1 到 50 個字。',
  QuestionPending: '上一個問題還在投票。',
  QuestionClosed: '這個問題的投票已經結束。',
  CannotVoteOwnQuestion: '不能回答自己的問題。',
  AlreadyVoted: '這題你已經回答過了。',
  InvalidVote: '不支援這個回答。',
  NotRoundOver: '本局還沒結束。',
  NoRoomAvailable: '目前房間數已滿，請稍後再試。',
  InvalidTimeLimit: '不支援這個時限。',
  TooManyRoomCreations: '建立房間太頻繁，請等一分鐘再試。',
  TooManyOpenRooms: '你的網路已經開了太多房間，請先離開不用的房間。',
  TooManyWrongRoomCodes: '輸入錯誤的房號太多次，請十分鐘後再試。',
}

const CONNECTION_ERROR = '連線中斷，請稍後再試。'

const retryDelay = (attempt: number) => Math.min(500 * 2 ** attempt, 5000)

export type ConnectionStatus = 'connecting' | 'connected' | 'reconnecting'

export function useGameHub() {
  const [status, setStatus] = useState<ConnectionStatus>('connecting')
  const [room, setRoom] = useState<RoomStateDto | null>(null)
  const [error, setError] = useState<string | null>(null)
  const connectionRef = useRef<HubConnection | null>(null)
  // 離開房間後仍可能收到途中的推播，用玩家 ID 辨識並忽略。
  const leftPlayerIds = useRef(new Set<string>())

  useEffect(() => {
    let disposed = false
    let retryTimer: number | undefined

    const connection = new HubConnectionBuilder()
      .withUrl('/gamehub')
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: (context) => retryDelay(context.previousRetryCount),
      })
      .configureLogging(LogLevel.Warning)
      .build()
    connectionRef.current = connection

    const handlers: GameClient = {
      RoomStateUpdated(state) {
        if (leftPlayerIds.current.has(state.selfPlayerId)) return
        setRoom((current) =>
          current?.selfPlayerId === state.selfPlayerId && current.version > state.version
            ? current
            : state,
        )
      },
      SessionReplaced() {
        clearSession()
        setRoom(null)
        setError('你已經在另一個分頁回到遊戲，這個分頁已離開房間。')
      },
      RoomClosed() {
        clearSession()
        setRoom(null)
        setError('房間太久沒有人操作，已經自動關閉。')
      },
    }
    connection.on('RoomStateUpdated', handlers.RoomStateUpdated)
    connection.on('SessionReplaced', handlers.SessionReplaced)
    connection.on('RoomClosed', handlers.RoomClosed)

    // 每次連上（含重新連線）都是新的 connection id，需以憑證取回座位。
    async function resumeSession() {
      const session = loadSession()
      if (session) {
        const result = await connection.invoke<HubDataResult<JoinRoomResult>>(
          'RejoinRoom',
          session.roomCode,
          session.sessionToken,
        )
        if (result.error !== null) {
          clearSession()
          setRoom(null)
          setError(ERROR_MESSAGES[result.error])
        }
      }
      setStatus('connected')
    }

    // withAutomaticReconnect 不處理「第一次就連不上」，因此自行重試。
    async function start(attempt = 0) {
      try {
        await connection.start()
      } catch {
        if (!disposed) retryTimer = window.setTimeout(() => start(attempt + 1), retryDelay(attempt))
        return
      }
      // 若在取回座位途中又斷線，onreconnected 會再試一次。
      if (!disposed) await resumeSession().catch(() => undefined)
    }

    connection.onreconnecting(() => setStatus('reconnecting'))
    connection.onreconnected(() => void resumeSession().catch(() => undefined))

    // 延後啟動，讓 StrictMode 的第一次掛載在真正連線前就被取消。
    retryTimer = window.setTimeout(() => start(), 0)

    return () => {
      disposed = true
      window.clearTimeout(retryTimer)
      void connection.stop()
    }
  }, [])

  const invoke = useCallback(
    async <T extends HubResult>(method: string, ...args: unknown[]): Promise<T | null> => {
      setError(null)
      const connection = connectionRef.current
      if (connection?.state !== HubConnectionState.Connected) {
        setError(CONNECTION_ERROR)
        return null
      }
      try {
        const result = await connection.invoke<T>(method, ...args)
        if (result.error !== null) setError(ERROR_MESSAGES[result.error])
        return result
      } catch {
        setError(CONNECTION_ERROR)
        return null
      }
    },
    [],
  )

  const join = useCallback(
    async (method: 'CreateRoom' | 'JoinRoom', ...args: string[]) => {
      const result = await invoke<HubDataResult<JoinRoomResult>>(method, ...args)
      if (result?.data) saveSession(result.data)
    },
    [invoke],
  )

  const createRoom = useCallback((nickname: string) => join('CreateRoom', nickname), [join])

  const joinRoom = useCallback(
    (roomCode: string, nickname: string) => join('JoinRoom', roomCode, nickname),
    [join],
  )

  const startGame = useCallback(async () => {
    await invoke('StartGame')
  }, [invoke])

  const setTurnTimeLimit = useCallback(
    async (seconds: number | null) => {
      await invoke('SetTurnTimeLimit', seconds)
    },
    [invoke],
  )

  const setVoteTimeLimit = useCallback(
    async (seconds: number | null) => {
      await invoke('SetVoteTimeLimit', seconds)
    },
    [invoke],
  )

  const submitName = useCallback(
    async (name: string) => {
      await invoke('SubmitName', name)
    },
    [invoke],
  )

  const askQuestion = useCallback(
    async (text: string) => {
      await invoke('AskQuestion', text)
    },
    [invoke],
  )

  const guessName = useCallback(
    async (name: string) => {
      await invoke('GuessName', name)
    },
    [invoke],
  )

  const playAgain = useCallback(async () => {
    await invoke('PlayAgain')
  }, [invoke])

  const submitVote = useCallback(
    async (questionId: number, answer: VoteAnswer) => {
      await invoke('SubmitVote', questionId, answer)
    },
    [invoke],
  )

  const selfPlayerId = room?.selfPlayerId
  const leaveRoom = useCallback(async () => {
    const result = await invoke('LeaveRoom')
    // NotInRoom 代表後端早已移除這個座位，前端同樣要離開。
    if (selfPlayerId && (result?.error === null || result?.error === 'NotInRoom')) {
      leftPlayerIds.current.add(selfPlayerId)
      clearSession()
      setRoom(null)
    }
  }, [invoke, selfPlayerId])

  return {
    status,
    room,
    error,
    createRoom,
    joinRoom,
    setTurnTimeLimit,
    setVoteTimeLimit,
    startGame,
    submitName,
    askQuestion,
    guessName,
    submitVote,
    playAgain,
    leaveRoom,
  }
}
