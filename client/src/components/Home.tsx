import { useState, type FormEvent } from 'react'
import { usePending } from '../usePending'

interface HomeProps {
  connected: boolean
  onCreate: (nickname: string) => Promise<void>
  onJoin: (roomCode: string, nickname: string) => Promise<void>
}

export function Home({ connected, onCreate, onJoin }: HomeProps) {
  const [nickname, setNickname] = useState('')
  const [roomCode, setRoomCode] = useState('')
  const [pending, run] = usePending()

  const code = roomCode.trim()
  const canCreate = connected && !pending && nickname.trim() !== ''
  const canJoin = canCreate && code.length === 4

  function handleJoin(event: FormEvent) {
    event.preventDefault()
    if (canJoin) void run(() => onJoin(code, nickname))
  }

  return (
    <section className="home">
      <header>
        <h1 className="note">猜名字</h1>
        <p>大家都看得到你額頭上的名字，只有你看不到。</p>
      </header>

      <form onSubmit={handleJoin}>
        <label>
          你的暱稱
          <input
            value={nickname}
            onChange={(e) => setNickname(e.target.value)}
            maxLength={12}
            autoComplete="nickname"
            autoFocus
          />
        </label>

        <label>
          房號
          <input
            className="code-input"
            value={roomCode}
            onChange={(e) => setRoomCode(e.target.value)}
            maxLength={4}
            autoComplete="off"
            autoCapitalize="characters"
            spellCheck={false}
          />
        </label>
        <button type="submit" className="primary" disabled={!canJoin}>
          加入房間
        </button>

        <p className="divider">還沒有房號？</p>
        <button type="button" disabled={!canCreate} onClick={() => run(() => onCreate(nickname))}>
          建立新房間
        </button>
      </form>
    </section>
  )
}
