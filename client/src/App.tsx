import { Home } from './components/Home'
import { Room } from './components/Room'
import { useGameHub } from './useGameHub'

export function App() {
  const hub = useGameHub()
  const { status, room, error } = hub
  const connected = status === 'connected'

  return (
    <main>
      {status === 'reconnecting' && (
        <p className="banner" role="status">
          連線中斷，正在重新連線…
        </p>
      )}
      {error && (
        <p className="banner banner-error" role="alert">
          {error}
        </p>
      )}

      {room ? (
        <Room
          room={room}
          connected={connected}
          onSetTurnTimeLimit={hub.setTurnTimeLimit}
          onSetVoteTimeLimit={hub.setVoteTimeLimit}
          onStart={hub.startGame}
          onSubmitName={hub.submitName}
          onAsk={hub.askQuestion}
          onGuess={hub.guessName}
          onVote={hub.submitVote}
          onPlayAgain={hub.playAgain}
          onLeave={hub.leaveRoom}
        />
      ) : status === 'connecting' ? (
        <p className="loading" role="status">
          正在連線到伺服器…
        </p>
      ) : (
        <Home connected={connected} onCreate={hub.createRoom} onJoin={hub.joinRoom} />
      )}
    </main>
  )
}
