import { useEffect, useState } from 'react'

const WARNING_SECONDS = 10

/** 只負責顯示；實際換人由後端決定。 */
export function Countdown({ remainingMs }: { remainingMs: number }) {
  // 以截止時間計算而非逐次遞減，分頁在背景被降速後仍會顯示正確秒數。
  const [deadline] = useState(() => performance.now() + remainingMs)
  const [now, setNow] = useState(() => performance.now())

  useEffect(() => {
    const timer = window.setInterval(() => setNow(performance.now()), 200)
    return () => window.clearInterval(timer)
  }, [])

  const seconds = Math.max(0, Math.ceil((deadline - now) / 1000))
  return (
    // 關閉即時播報，否則螢幕報讀軟體會每秒唸一次。
    <p
      className={seconds <= WARNING_SECONDS ? 'countdown urgent' : 'countdown'}
      role="timer"
      aria-live="off"
    >
      剩下 <strong>{seconds}</strong> 秒
    </p>
  )
}
