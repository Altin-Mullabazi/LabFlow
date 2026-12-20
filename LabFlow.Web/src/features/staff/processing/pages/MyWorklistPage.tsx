import { useCallback, useState } from 'react'
import { Link, useLocation } from 'react-router'
import { Alert, EmptyState, LoadingRows } from '../../../../shared/feedback'
import { RefreshIcon } from '../../../../shared/icons'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { getProfile } from '../../session'
import { useStaffErrorHandler } from '../../samples/errors'
import { getWorklist, startProcess } from '../api'
import { pageSize } from '../limits'
import { Pager } from '../Pager'
import type { ResultLocationState, WorklistItem, WorklistLocationState } from '../types'
import { usePagedList } from '../useList'
import { WorklistTable } from '../WorklistTable'
import '../../samples/samples.css'
import '../processing.css'

/** The technician's own running work: start an assigned process, then record its result. */
export function MyWorklistPage() {
  usePageTitle('Lista ime e punës')
  const location = useLocation()
  const fromState = (location.state as WorklistLocationState | null) ?? {}
  const handleError = useStaffErrorHandler()
  // The id comes from the profile loaded after login, never from the token.
  const employeeId = getProfile()?.employeeId ?? null
  const load = useCallback(
    (page: number, signal: AbortSignal) => getWorklist(employeeId!, page, signal),
    [employeeId],
  )
  const { page, setPage, state, reload } = usePagedList<WorklistItem>(employeeId === null ? null : load)
  const [busy, setBusy] = useState<number | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  async function start(item: WorklistItem) {
    setBusy(item.processId)
    setError(null)
    setNotice(null)
    try {
      await startProcess(item.processId)
      setNotice(`Analiza ${item.analysisTypeCode} u fillua.`)
      reload()
    } catch (e) {
      const message = handleError(e)
      if (message !== null) setError(message)
    } finally {
      setBusy(null)
    }
  }

  const shownNotice = notice ?? fromState.notice ?? null

  return (
    <section className="stack stack-lg">
      <header className="page-header cluster cluster-between">
        <h1 className="page-title">Lista ime e punës</h1>
        <button type="button" className="btn btn-secondary btn-sm" onClick={reload}>
          <RefreshIcon />
          Rifresko
        </button>
      </header>

      {shownNotice && <Alert kind="success">{shownNotice}</Alert>}
      {error && <Alert kind="error">{error}</Alert>}

      {state.kind === 'loading' && <LoadingRows label="Duke ngarkuar listën e punës…" />}
      {state.kind === 'error' && <Alert kind="error">{state.message}</Alert>}
      {state.kind === 'ready' && state.items.length === 0 && <EmptyState title="Nuk keni analiza për t'u kryer." />}
      {state.kind === 'ready' && state.items.length > 0 && (
        <WorklistTable
          items={state.items}
          actions={(item) =>
            item.status === 'Assigned' ? (
              <button
                type="button"
                className="btn btn-primary btn-sm"
                disabled={busy !== null}
                onClick={() => void start(item)}
              >
                Fillo
              </button>
            ) : item.status === 'Processing' ? (
              <Link
                to={`/staff/processes/${item.processId}/result`}
                state={
                  {
                    analysisTypeCode: item.analysisTypeCode,
                    analysisTypeName: item.analysisTypeName,
                    sampleId: item.sampleId,
                  } satisfies ResultLocationState
                }
                className="btn btn-secondary btn-sm"
              >
                Regjistro rezultatin
              </Link>
            ) : null
          }
        />
      )}
      {state.kind === 'ready' && (
        <Pager page={page} hasNext={state.items.length === pageSize} onPage={setPage} />
      )}
    </section>
  )
}
