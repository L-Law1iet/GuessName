import { useState, type FormEvent } from 'react'
import type { QuestionDto, RoomStateDto, TurnResultDto } from '../types/contracts'
import { usePending } from '../usePending'
import { Countdown } from './Countdown'

interface TurnPanelProps {
  room: RoomStateDto
  connected: boolean
  onAsk: (text: string) => Promise<void>
  onGuess: (name: string) => Promise<void>
  onVote: (questionId: number, isYes: boolean) => Promise<void>
}

function describeTurn(turn: TurnResultDto) {
  switch (turn.kind) {
    case 'Ask':
      return `「${turn.text}」的回答：是 ${turn.yesCount}、不是 ${turn.noCount}`
    case 'Guess':
      return `${turn.playerNickname} 猜「${turn.text}」，${turn.isCorrect ? '猜中了！' : '猜錯了。'}`
    case 'Timeout':
      return `${turn.playerNickname} 的時間到，自動跳過。`
  }
}

export function TurnPanel({ room, connected, onAsk, onGuess, onVote }: TurnPanelProps) {
  const question = room.currentQuestion
  const lastTurn = room.history.at(-1)
  const current = room.players.find((p) => p.id === room.currentPlayerId)
  const isMyTurn = current?.id === room.selfPlayerId

  return (
    <section className="turn" aria-live="polite">
      {!question && lastTurn && <p className="last-turn">{describeTurn(lastTurn)}</p>}
      {room.remainingMs !== null && (
        // 每份新狀態都以後端的剩餘時間重新校正。
        <Countdown key={room.version} remainingMs={room.remainingMs} />
      )}
      {question ? (
        <Voting
          key={question.id}
          room={room}
          question={question}
          connected={connected}
          onVote={onVote}
        />
      ) : isMyTurn ? (
        <ActionForm connected={connected} onAsk={onAsk} onGuess={onGuess} />
      ) : (
        <>
          <h3>輪到 {current?.nickname}</h3>
          <p>等對方提問或猜名字。</p>
        </>
      )}
    </section>
  )
}

const ACTIONS = {
  ask: {
    tab: '提問',
    label: '問一個是非題',
    placeholder: '例如：我還活著嗎？',
    maxLength: 100,
    submit: '送出問題',
  },
  guess: {
    tab: '猜名字',
    label: '我是誰？',
    placeholder: '猜錯就換下一位',
    maxLength: 30,
    submit: '送出答案',
  },
} as const

type Action = keyof typeof ACTIONS

function ActionForm({
  connected,
  onAsk,
  onGuess,
}: Pick<TurnPanelProps, 'connected' | 'onAsk' | 'onGuess'>) {
  const [action, setAction] = useState<Action>('ask')
  // 各自保留草稿，切換時不會把問題誤當成答案送出。
  const [drafts, setDrafts] = useState<Record<Action, string>>({ ask: '', guess: '' })
  const [pending, run] = usePending()

  const config = ACTIONS[action]
  const text = drafts[action]
  const canSubmit = connected && !pending && text.trim() !== ''

  function handleSubmit(event: FormEvent) {
    event.preventDefault()
    if (canSubmit) void run(() => (action === 'ask' ? onAsk(text) : onGuess(text)))
  }

  return (
    <form onSubmit={handleSubmit}>
      <div className="turn-heading">
        <h3>輪到你了</h3>
        <div className="action-tabs" role="group" aria-label="選擇行動">
          {(Object.keys(ACTIONS) as Action[]).map((key) => (
            <button
              key={key}
              type="button"
              aria-pressed={key === action}
              disabled={pending}
              onClick={() => setAction(key)}
            >
              {ACTIONS[key].tab}
            </button>
          ))}
        </div>
      </div>
      <label htmlFor="action-text">{config.label}</label>
      <div className="field-row">
        <input
          id="action-text"
          value={text}
          onChange={(e) => setDrafts({ ...drafts, [action]: e.target.value })}
          placeholder={config.placeholder}
          maxLength={config.maxLength}
          autoComplete="off"
        />
        <button type="submit" className="primary" disabled={!canSubmit}>
          {config.submit}
        </button>
      </div>
    </form>
  )
}

interface VotingProps extends Pick<TurnPanelProps, 'room' | 'connected' | 'onVote'> {
  question: QuestionDto
}

function Voting({ room, question, connected, onVote }: VotingProps) {
  const [pending, run] = usePending()
  const asker = room.players.find((p) => p.id === question.askerId)
  const isAsker = question.askerId === room.selfPlayerId
  const canVote = !isAsker && !question.votedPlayerIds.includes(room.selfPlayerId)
  const waiting = room.players.filter(
    (p) => p.id !== question.askerId && !question.votedPlayerIds.includes(p.id),
  )

  return (
    <>
      <p>{isAsker ? '你的問題' : `${asker?.nickname} 問`}</p>
      <h3>{question.text}</h3>
      {canVote ? (
        <div className="vote-buttons">
          {[true, false].map((isYes) => (
            <button
              key={String(isYes)}
              type="button"
              className="primary"
              disabled={!connected || pending}
              onClick={() => run(() => onVote(question.id, isYes))}
            >
              {isYes ? '是' : '不是'}
            </button>
          ))}
        </div>
      ) : (
        <p>還在等 {waiting.map((p) => p.nickname).join('、')} 回答。</p>
      )}
    </>
  )
}
