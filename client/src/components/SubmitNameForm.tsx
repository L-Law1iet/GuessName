import { useState, type FormEvent } from 'react'
import type { RoomStateDto } from '../types/contracts'
import { usePending } from '../usePending'

interface SubmitNameFormProps {
  room: RoomStateDto
  connected: boolean
  onSubmit: (name: string) => Promise<void>
}

export function SubmitNameForm({ room, connected, onSubmit }: SubmitNameFormProps) {
  const [name, setName] = useState('')
  const [pending, run] = usePending()

  const hasSubmitted = room.players.some((p) => p.id === room.selfPlayerId && p.hasSubmitted)
  if (hasSubmitted) {
    const waiting = room.players.filter((p) => !p.hasSubmitted).length
    return (
      <p className="submit-name" role="status">
        題目已送出，還在等 {waiting} 位玩家出題。
      </p>
    )
  }

  const canSubmit = connected && !pending && name.trim() !== ''

  function handleSubmit(event: FormEvent) {
    event.preventDefault()
    if (canSubmit) void run(() => onSubmit(name))
  }

  return (
    <form className="submit-name" onSubmit={handleSubmit}>
      <label htmlFor="submit-name">寫下一個大家都認識的人名</label>
      <div className="field-row">
        <input
          id="submit-name"
          value={name}
          onChange={(e) => setName(e.target.value)}
          maxLength={30}
          autoComplete="off"
          aria-describedby="submit-name-hint"
          autoFocus
        />
        <button type="submit" className="primary" disabled={!canSubmit}>
          送出題目
        </button>
      </div>
      <p id="submit-name-hint">這個名字會隨機貼到另一位玩家頭上，送出後不能修改。</p>
    </form>
  )
}
