import type { JoinRoomResult } from './types/contracts'

// 使用 sessionStorage：重新整理後可回到原座位，而不同分頁仍是不同玩家。
const KEY = 'guess-name:session'

type Session = Pick<JoinRoomResult, 'roomCode' | 'sessionToken'>

export function loadSession(): Session | null {
  const raw = sessionStorage.getItem(KEY)
  return raw ? (JSON.parse(raw) as Session) : null
}

export function saveSession({ roomCode, sessionToken }: Session) {
  sessionStorage.setItem(KEY, JSON.stringify({ roomCode, sessionToken }))
}

export function clearSession() {
  sessionStorage.removeItem(KEY)
}
