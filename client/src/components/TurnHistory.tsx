import type { TurnKind, TurnResultDto } from '../types/contracts'

const ACTION_LABELS: Record<TurnKind, string> = {
  Ask: '問',
  Guess: '猜',
  Timeout: '時間到，自動跳過',
}

interface TurnHistoryProps {
  history: TurnResultDto[]
  selfPlayerId: string
}

/**
 * 已結束的回合，最新的在最上面。
 * 自己問過的問題另外置頂整理，完整紀錄中也會醒目標示。
 */
export function TurnHistory({ history, selfPlayerId }: TurnHistoryProps) {
  const isMine = (turn: TurnResultDto) => turn.kind === 'Ask' && turn.playerId === selfPlayerId
  const mine = history.filter(isMine).reverse()

  return (
    <section className="history">
      {mine.length > 0 && (
        <div className="my-questions">
          <h2>我問過的問題</h2>
          <ol reversed>
            {mine.map((turn, index) => (
              <li key={index}>
                <span className="history-text">{turn.text}</span>
                <Tally turn={turn} />
              </li>
            ))}
          </ol>
        </div>
      )}

      <h2>歷史紀錄</h2>
      {history.length === 0 ? (
        <p>還沒有人行動。</p>
      ) : (
        <ol reversed>
          {history
            .map((turn, index) => (
              <li key={index} className={isMine(turn) ? 'mine' : undefined}>
                {isMine(turn) && <span className="mine-badge">我的問題</span>}
                <span className="history-text">
                  <span className="history-actor">
                    {turn.playerNickname} {ACTION_LABELS[turn.kind]}
                  </span>{' '}
                  {turn.text}
                </span>
                <Tally turn={turn} />
              </li>
            ))
            .reverse()}
        </ol>
      )}
    </section>
  )
}

function Tally({ turn }: { turn: TurnResultDto }) {
  switch (turn.kind) {
    case 'Ask':
      return (
        <span className="tally">
          <span>是 {turn.yesCount}</span>
          <span>不是 {turn.noCount}</span>
          <span>不明白 {turn.unclearCount}</span>
        </span>
      )
    case 'Guess':
      return <span className="tally">{turn.isCorrect ? '猜中' : '猜錯'}</span>
    case 'Timeout':
      return null
  }
}
