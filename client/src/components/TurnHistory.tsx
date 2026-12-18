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

/** 已結束的回合，最新的在最上面；自己問過的問題會醒目標示。 */
export function TurnHistory({ history, selfPlayerId }: TurnHistoryProps) {
  return (
    <section className="history">
      <h2>歷史紀錄</h2>
      {history.length === 0 ? (
        <p>還沒有人行動。</p>
      ) : (
        <ol reversed>
          {history
            .map((turn, index) => {
              const isMine = turn.kind === 'Ask' && turn.playerId === selfPlayerId
              return (
                <li key={index} className={isMine ? 'mine' : undefined}>
                  {isMine && <span className="mine-badge">我的問題</span>}
                  <span className="history-text">
                    <span className="history-actor">
                      {turn.playerNickname} {ACTION_LABELS[turn.kind]}
                    </span>{' '}
                    {turn.text}
                  </span>
                  {turn.kind === 'Ask' && (
                    <span className="tally">
                      <span>是 {turn.yesCount}</span>
                      <span>不是 {turn.noCount}</span>
                      <span>不明白 {turn.unclearCount}</span>
                    </span>
                  )}
                  {turn.kind === 'Guess' && (
                    <span className="tally">{turn.isCorrect ? '猜中' : '猜錯'}</span>
                  )}
                </li>
              )
            })
            .reverse()}
        </ol>
      )}
    </section>
  )
}
