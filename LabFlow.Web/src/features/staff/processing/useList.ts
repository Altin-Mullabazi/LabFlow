import { useCallback, useEffect, useState } from 'react'
import { isAbort, useStaffErrorHandler } from '../samples/errors'

export type ListState<T> = { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'ready'; items: T[] }

/**
 * Loads one page of a list with `load(page, signal)`; `reload` loads the same page again. An ended session goes to
 * the login page (useStaffErrorHandler); `key` restarts at page 1 when it changes (e.g. another technician).
 */
export function usePagedList<T>(load: ((page: number, signal: AbortSignal) => Promise<T[]>) | null, key: unknown = null) {
  const handleError = useStaffErrorHandler()
  const [page, setPage] = useState(1)
  const [pageKey, setPageKey] = useState(key)
  const [version, setVersion] = useState(0)
  const [state, setState] = useState<ListState<T>>({ kind: 'loading' })

  if (pageKey !== key) {
    setPageKey(key)
    setPage(1)
  }

  useEffect(() => {
    if (load === null) return
    const controller = new AbortController()
    load(page, controller.signal)
      .then((items) => setState({ kind: 'ready', items }))
      .catch((e: unknown) => {
        if (isAbort(e)) return
        const message = handleError(e)
        if (message !== null) setState({ kind: 'error', message })
      })
    return () => controller.abort()
  }, [load, page, version, handleError])

  const reload = useCallback(() => setVersion((v) => v + 1), [])
  return { page, setPage, state, reload }
}
