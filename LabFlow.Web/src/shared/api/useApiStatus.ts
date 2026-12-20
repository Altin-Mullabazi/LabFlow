import { useCallback, useEffect, useState } from 'react'
import { apiGet } from './client'

export type ApiStatus = 'checking' | 'ready' | 'down'

/** Checks GET /health once on mount; retry() checks again. */
export function useApiStatus(): { status: ApiStatus; retry: () => void } {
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

  return { status, retry }
}
