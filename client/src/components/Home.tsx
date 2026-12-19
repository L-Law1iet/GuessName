import { useState, type FormEvent } from 'react'
import { usePending } from '../usePending'
import { AppVersion } from './AppVersion'
import { GitHubLink } from './GitHubLink'

interface HomeProps {
  connected: boolean
  onCreate: (nickname: string) => Promise<void>
  onJoin: (roomCode: string, nickname: string) => Promise<void>
}

/** 只保留前 4 個數字；全形數字會先轉成半形。 */
const toDigits = (text: string) => text.normalize('NFKC').replace(/\D/g, '').slice(0, 4)

export function Home({ connected, onCreate, onJoin }: HomeProps) {
  const [nickname, setNickname] = useState('')
  const [roomCode, setRoomCode] = useState('')
  const [pending, run] = usePending()

  const hasNickname = nickname.trim() !== ''
  const canCreate = connected && !pending && hasNickname
  const canJoin = canCreate && roomCode.length === 4

  function handleJoin(event: FormEvent) {
    event.preventDefault()
    if (canJoin) void run(() => onJoin(roomCode, nickname))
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
            onChange={(e) => setRoomCode(toDigits(e.target.value))}
            inputMode="numeric"
            placeholder="4 位數字"
            autoComplete="off"
          />
        </label>
        <button type="submit" className="primary" disabled={!canJoin}>
          加入房間
        </button>

        <p className="divider">還沒有房號？</p>
        <button
          type="button"
          disabled={!canCreate}
          aria-describedby={hasNickname ? undefined : 'nickname-hint'}
          onClick={() => run(() => onCreate(nickname))}
        >
          建立新房間
        </button>
        {!hasNickname && (
          <p id="nickname-hint" className="hint">
            請先在上方輸入暱稱，才能建立或加入房間。
          </p>
        )}
      </form>

      <footer className="home-footer">
        <GitHubLink />
        <AppVersion />
      </footer>
    </section>
  )
}
