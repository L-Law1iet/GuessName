import type { RoomStateDto } from '../types/contracts'
import { usePending } from '../usePending'

interface RankingProps {
  room: RoomStateDto
  connected: boolean
  onPlayAgain: () => Promise<void>
}

export function Ranking({ room, connected, onPlayAgain }: RankingProps) {
  const [pending, run] = usePending()
  const ranking = room.players.toSorted((a, b) => (a.rank ?? Infinity) - (b.rank ?? Infinity))

  return (
    <section className="ranking">
      <h2>最終名次</h2>
      <ol>
        {ranking.map((player) => (
          <li key={player.id}>
            <span className="rank">{player.rank}</span>
            <strong>
              {player.nickname}
              {player.id === room.selfPlayerId && '（你）'}
            </strong>
            {!player.isFinished && <span>沒有猜中</span>}
          </li>
        ))}
      </ol>

      {room.selfPlayerId === room.hostPlayerId ? (
        <button
          type="button"
          className="primary"
          disabled={!connected || pending}
          onClick={() => run(onPlayAgain)}
        >
          再來一局
        </button>
      ) : (
        <p role="status">等待房主再來一局。</p>
      )}
    </section>
  )
}
