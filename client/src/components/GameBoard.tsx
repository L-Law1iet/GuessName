import type { RoomStateDto } from '../types/contracts'
import { Avatar } from './Avatar'

export function GameBoard({ room }: { room: RoomStateDto }) {
  const question = room.currentQuestion

  return (
    <ul className="board">
      {room.players.map((player) => {
        const isCurrent = player.id === room.currentPlayerId
        return (
          <li
            key={player.id}
            className={player.isConnected ? undefined : 'offline'}
            aria-current={isCurrent || undefined}
          >
            {/* 後端不會傳來自己的題目，因此 null 就代表還不能看。 */}
            <p className="note name-note">{player.assignedName ?? '???'}</p>
            <Avatar playerId={player.id} nickname={player.nickname} />
            <strong>{player.nickname}</strong>
            <span className="tags">
              {player.id === room.selfPlayerId && <span>你</span>}
              {isCurrent && <span>行動中</span>}
              {question?.votedPlayerIds.includes(player.id) && <span>已回答</span>}
              {player.rank !== null && <span>第 {player.rank} 名</span>}
              {!player.isConnected && <span>已斷線</span>}
            </span>
          </li>
        )
      })}
    </ul>
  )
}
