import { useCallback, useEffect, useState } from 'react'
import { apiGet } from '../../shared/api/client'

type ApiStatus = 'checking' | 'ready' | 'down'

/** The home page: the API status from GET /health. */
export function HomePage() {
  const [status, setStatus] = useState<ApiStatus>('checking')
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    apiGet<unknown>('/health', controller.signal)
      .then(() => setStatus('ready'))
      .catch(() => {
        if (!controller.signal.aborted) setStatus('down')
      })
    return () => controller.abort()
  }, [attempt])

  const retry = useCallback(() => {
    setStatus('checking')
    setAttempt((n) => n + 1)
  }, [])

  return (
    <section>
      <h1>LabFlow</h1>
      {status === 'checking' && <p className="status">Duke kontrolluar API-n…</p>}
      {status === 'ready' && <p className="status status-ready">API gati</p>}
      {status === 'down' && (
        <p className="status status-down">
          API nuk përgjigjet{' '}
          <button type="button" onClick={retry}>
            Provo përsëri
          </button>
        </p>
      )}
    </section>
  )
}
