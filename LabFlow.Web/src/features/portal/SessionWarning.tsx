import { useEffect, useState } from 'react'
import { getExpiry } from './session'

/** Seconds before expiry from which the warning is shown. */
export const warnFromSeconds = 120

const mmss = (seconds: number) => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`
const message = (seconds: number) => `Sesioni skadon për ${mmss(seconds)}. Pas skadimit duhet të hyni përsëri me kod.`

/** The moment announced to screen readers: 2:00, then 1:00, then 0:30; the visible countdown is not announced. */
function announced(seconds: number): number {
  return seconds <= 30 ? 30 : seconds <= 60 ? 60 : warnFromSeconds
}

/**
 * Warns during the last two minutes of the patient session. The token cannot be renewed, so it offers only to log out.
 */
export function SessionWarning({ onLogOut }: { onLogOut: () => void }) {
  const [now, setNow] = useState(() => Date.now())

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000)
    return () => window.clearInterval(timer)
  }, [])

  const expiry = getExpiry()
  if (expiry === null) return null
  const seconds = Math.max(0, Math.ceil((expiry - now) / 1000))
  if (seconds > warnFromSeconds || seconds === 0) return null

  return (
    <div className="alert alert-info session-warning">
      <p aria-hidden="true">{message(seconds)}</p>
      <p className="visually-hidden" aria-live="polite" data-testid="session-announcement">
        {message(announced(seconds))}
      </p>
      <button type="button" className="btn btn-secondary btn-sm" onClick={onLogOut}>
        Dil tani
      </button>
    </div>
  )
}
