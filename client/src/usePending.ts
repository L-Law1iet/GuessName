import { useState } from 'react'

/** 執行非同步操作期間回報 pending，避免重複送出。 */
export function usePending() {
  const [pending, setPending] = useState(false)

  async function run(action: () => Promise<void>) {
    setPending(true)
    try {
      await action()
    } finally {
      setPending(false)
    }
  }

  return [pending, run] as const
}
