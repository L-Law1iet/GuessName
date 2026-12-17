import { useId } from 'react'
import { usePending } from '../usePending'

const describe = (seconds: number | null) => (seconds === null ? '不限時' : `${seconds} 秒`)

interface TimeLimitProps {
  label: string
  /** null 代表不限時。 */
  options: (number | null)[]
  value: number | null
  /** 只有房主可以修改，其他人只能看到目前的設定。 */
  editable: boolean
  connected: boolean
  onChange: (seconds: number | null) => Promise<void>
}

export function TimeLimit({
  label,
  options,
  value,
  editable,
  connected,
  onChange,
}: TimeLimitProps) {
  const [pending, run] = usePending()
  const labelId = useId()

  if (!editable) {
    return (
      <p>
        {label}：{describe(value)}
      </p>
    )
  }

  return (
    <div className="time-limit" role="group" aria-labelledby={labelId}>
      <span id={labelId}>{label}</span>
      <div className="action-tabs">
        {options.map((seconds) => (
          <button
            key={describe(seconds)}
            type="button"
            aria-pressed={seconds === value}
            disabled={!connected || pending}
            onClick={() => run(() => onChange(seconds))}
          >
            {describe(seconds)}
          </button>
        ))}
      </div>
    </div>
  )
}
