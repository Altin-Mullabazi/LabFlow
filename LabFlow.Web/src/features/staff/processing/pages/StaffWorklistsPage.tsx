import { useCallback, useEffect, useState } from 'react'
import { Alert, EmptyState, LoadingRows } from '../../../../shared/feedback'
import { RefreshIcon } from '../../../../shared/icons'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { listTechnicians } from '../../samples/api'
import { isAbort, useStaffErrorHandler } from '../../samples/errors'
import type { TechnicianItem } from '../../samples/types'
import { getWorklist } from '../api'
import { pageSize } from '../limits'
import { Pager } from '../Pager'
import type { WorklistItem } from '../types'
import { usePagedList } from '../useList'
import { WorklistTable } from '../WorklistTable'
import '../../samples/samples.css'
import '../processing.css'

/** The worklist of any active technician, read only, for lab employees and administrators. */
export function StaffWorklistsPage() {
  usePageTitle('Lista e punës e punonjësve')
  const handleError = useStaffErrorHandler()
  const [technicians, setTechnicians] = useState<TechnicianItem[] | null>(null)
  const [techError, setTechError] = useState<string | null>(null)
  const [technicianId, setTechnicianId] = useState('')

  useEffect(() => {
    const controller = new AbortController()
    listTechnicians(controller.signal)
      .then(setTechnicians)
      .catch((e: unknown) => {
        if (isAbort(e)) return
        const message = handleError(e)
        if (message !== null) setTechError(message)
      })
    return () => controller.abort()
  }, [handleError])

  const load = useCallback(
    (page: number, signal: AbortSignal) => getWorklist(Number(technicianId), page, signal),
    [technicianId],
  )
  const { page, setPage, state, reload } = usePagedList<WorklistItem>(technicianId ? load : null, technicianId)

  return (
    <section className="stack stack-lg">
      <header className="page-header cluster cluster-between">
        <h1 className="page-title">Lista e punës e punonjësve</h1>
        {technicianId && (
          <button type="button" className="btn btn-secondary btn-sm" onClick={reload}>
            <RefreshIcon />
            Rifresko
          </button>
        )}
      </header>

      {techError && <Alert kind="error">{techError}</Alert>}
      {technicians === null && !techError && <LoadingRows label="Duke ngarkuar teknikët…" count={1} />}
      {technicians !== null && (
        <div className="card field">
          <label htmlFor="worklist-technician">Tekniku</label>
          <select
            id="worklist-technician"
            className="input"
            value={technicianId}
            onChange={(e) => setTechnicianId(e.target.value)}
          >
            <option value="">Zgjidhni teknikun</option>
            {technicians.map((t) => (
              <option key={t.employeeId} value={t.employeeId}>
                {t.specialization ? `${t.fullName} – ${t.specialization}` : t.fullName}
              </option>
            ))}
          </select>
        </div>
      )}

      {technicianId && state.kind === 'loading' && <LoadingRows label="Duke ngarkuar listën e punës…" />}
      {technicianId && state.kind === 'error' && <Alert kind="error">{state.message}</Alert>}
      {technicianId && state.kind === 'ready' && state.items.length === 0 && (
        <EmptyState title="Ky teknik nuk ka analiza në punë." />
      )}
      {technicianId && state.kind === 'ready' && state.items.length > 0 && <WorklistTable items={state.items} />}
      {technicianId && state.kind === 'ready' && (
        <Pager page={page} hasNext={state.items.length === pageSize} onPage={setPage} />
      )}
    </section>
  )
}
