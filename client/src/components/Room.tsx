import type { GamePhase, RoomStateDto, VoteAnswer } from '../types/contracts'
import { usePending } from '../usePending'
import { GameBoard } from './GameBoard'
import { PlayerList } from './PlayerList'
import { Ranking } from './Ranking'
import { SubmitNameForm } from './SubmitNameForm'
import { TimeLimit } from './TimeLimit'
import { TurnHistory } from './TurnHistory'
import { TurnPanel } from './TurnPanel'

const PHASE_LABELS: Record<GamePhase, string> = {
  Lobby: '等待玩家加入',
  Submitting: '出題階段',
  Playing: '遊玩中',
  RoundOver: '本局結束',
}

// 必須與後端 RoomManager 允許的選項一致。
const TURN_TIME_LIMITS = [null, 30, 60, 90]
const VOTE_TIME_LIMITS = [null, 15, 30, 60]

interface RoomProps {
  room: RoomStateDto
  connected: boolean
  onSetTurnTimeLimit: (seconds: number | null) => Promise<void>
  onSetVoteTimeLimit: (seconds: number | null) => Promise<void>
  onStart: () => Promise<void>
  onSubmitName: (name: string) => Promise<void>
  onAsk: (text: string) => Promise<void>
  onGuess: (name: string) => Promise<void>
  onVote: (questionId: number, answer: VoteAnswer) => Promise<void>
  onPlayAgain: () => Promise<void>
  onLeave: () => Promise<void>
}

export function Room({
  room,
  connected,
  onSetTurnTimeLimit,
  onSetVoteTimeLimit,
  onStart,
  onSubmitName,
  onAsk,
  onGuess,
  onVote,
  onPlayAgain,
  onLeave,
}: RoomProps) {
  const [pending, run] = usePending()
  const isHost = room.selfPlayerId === room.hostPlayerId
  const missing = room.minPlayers - room.players.filter((p) => p.isConnected).length

  return (
    <section className="room">
      <header>
        <div>
          <p className="label">房號</p>
          <h1 className="room-code">{room.roomCode}</h1>
        </div>
        <button type="button" disabled={!connected || pending} onClick={() => run(onLeave)}>
          離開房間
        </button>
      </header>

      <div className="room-status">
        <h2>{PHASE_LABELS[room.phase]}</h2>
        <span>
          {room.players.length} / {room.maxPlayers} 人
        </span>
      </div>

      {room.phase === 'Submitting' && (
        <SubmitNameForm room={room} connected={connected} onSubmit={onSubmitName} />
      )}

      {room.phase === 'Lobby' || room.phase === 'Submitting' ? (
        <PlayerList room={room} />
      ) : (
        <>
          <GameBoard room={room} />
          {room.phase === 'RoundOver' ? (
            <Ranking room={room} connected={connected} onPlayAgain={onPlayAgain} />
          ) : (
            <TurnPanel
              room={room}
              connected={connected}
              onAsk={onAsk}
              onGuess={onGuess}
              onVote={onVote}
            />
          )}
          <TurnHistory history={room.history} selfPlayerId={room.selfPlayerId} />
        </>
      )}

      {room.phase === 'Lobby' && (
        <footer>
          <TimeLimit
            label="行動時限"
            options={TURN_TIME_LIMITS}
            value={room.turnTimeLimitSeconds}
            editable={isHost}
            connected={connected}
            onChange={onSetTurnTimeLimit}
          />
          <TimeLimit
            label="投票時限"
            options={VOTE_TIME_LIMITS}
            value={room.voteTimeLimitSeconds}
            editable={isHost}
            connected={connected}
            onChange={onSetVoteTimeLimit}
          />
          {isHost && (
            <button
              type="button"
              className="primary"
              disabled={!connected || pending || missing > 0}
              onClick={() => run(onStart)}
            >
              開始遊戲
            </button>
          )}
          <p role="status">
            {missing > 0
              ? `還需要 ${missing} 位在線玩家才能開始，把房號分享給朋友吧。`
              : isHost
                ? '人到齊後就可以開始。'
                : '等待房主開始遊戲。'}
          </p>
        </footer>
      )}
    </section>
  )
}
