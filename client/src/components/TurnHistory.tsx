import type { TurnResultDto } from '../types/contracts'

/** 已結束的回合，最新的在最上面。 */
export function TurnHistory({ history }: { history: TurnResultDto[] }) {
  return (
    <section className="history">
      <h2>歷史紀錄</h2>
      {history.length === 0 ? (
        <p>還沒有人行動。</p>
      ) : (
        <ol reversed>
          {history
            .map((turn, index) => (
              <li key={index}>
                <span className="history-text">
                  <span className="history-actor">
                    {turn.playerNickname} {turn.kind === 'Ask' ? '問' : '猜'}
                  </span>{' '}
                  {turn.text}
                </span>
                <span className="tally">
                  {turn.kind === 'Ask' ? (
                    <>
                      <span>是 {turn.yesCount}</span>
                      <span>不是 {turn.noCount}</span>
                    </>
                  ) : (
                    <span>{turn.isCorrect ? '猜中' : '猜錯'}</span>
                  )}
                </span>
              </li>
            ))
            .reverse()}
        </ol>
      )}
    </section>
  )
}
