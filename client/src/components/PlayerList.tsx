import type { RoomStateDto } from '../types/contracts'

export function PlayerList({ room }: { room: RoomStateDto }) {
  return (
    <ul className="players">
      {room.players.map((player) => (
        <li key={player.id} className={player.isConnected ? 'note' : 'note offline'}>
          <strong>{player.nickname}</strong>
          <span className="tags">
            {player.id === room.selfPlayerId && <span>你</span>}
            {player.id === room.hostPlayerId && <span>房主</span>}
            {room.phase === 'Submitting' && (
              <span>{player.hasSubmitted ? '已出題' : '出題中'}</span>
            )}
            {!player.isConnected && <span>已斷線</span>}
          </span>
        </li>
      ))}
    </ul>
  )
}
