import { useCallback, useEffect, useState } from 'react'
import { Link, useLocation, useParams } from 'react-router'
import { ApiError } from '../../../../shared/api/client'
import { Alert, LoadingRows } from '../../../../shared/feedback'
import { PrintIcon } from '../../../../shared/icons'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { getRole } from '../../session'
import { AssignPanel } from '../AssignPanel'
import { cancelProcess, cancelSample, completeSample, getSample, getSampleProcesses, listTechnicians, receiveSample } from '../api'
import { isAbort, useStaffErrorHandler } from '../errors'
import { formatDateTime } from '../format'
import { can, sampleRoles } from '../roles'
import { processStatus, resultStatus, sampleStatus } from '../statusLabels'
import type { ProcessSummary, SampleDetail, SampleLocationState, TechnicianItem } from '../types'
import '../samples.css'

type Load =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'ready'; sample: SampleDetail; processes: ProcessSummary[] }

/** One sample: barcode, data, status, the actions its status and the caller's role allow, and its processes. */
export function SampleDetailPage() {
  usePageTitle('Mostra')
  const id = Number(useParams().id)
  const location = useLocation()
  const fromState = (location.state as SampleLocationState | null) ?? {}
  const role = getRole()
  const handleError = useStaffErrorHandler()

  const [load, setLoad] = useState<Load>({ kind: 'loading' })
  const [technicians, setTechnicians] = useState<TechnicianItem[]>([])
  const [notice, setNotice] = useState<string | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [version, setVersion] = useState(0)
  const reload = useCallback(() => setVersion((v) => v + 1), [])

  useEffect(() => {
    const controller = new AbortController()
    Promise.all([getSample(id, controller.signal), getSampleProcesses(id, controller.signal)])
      .then(([sample, processes]) => setLoad({ kind: 'ready', sample, processes }))
      .catch((e: unknown) => {
        if (isAbort(e)) return
        const message =
          e instanceof ApiError && e.status === 404 ? 'Mostra nuk u gjet.' : handleError(e)
        if (message !== null) setLoad({ kind: 'error', message })
      })
    return () => controller.abort()
  }, [id, version, handleError])

  // Names of technicians for the processes table: only roles that may list them.
  useEffect(() => {
    if (!can(role, sampleRoles.assign)) return
    const controller = new AbortController()
    listTechnicians(controller.signal)
      .then(setTechnicians)
      .catch(() => {
        // The table falls back to the employee id.
      })
    return () => controller.abort()
  }, [role])

  async function run(action: () => Promise<void>, done: string, confirmText?: string) {
    if (confirmText && !window.confirm(confirmText)) return
    setBusy(true)
    setActionError(null)
    setNotice(null)
    try {
      await action()
      setNotice(done)
    } catch (e) {
      const message = handleError(e)
      if (message === null) return
      setActionError(message)
    } finally {
      setBusy(false)
    }
    reload()
  }

  if (load.kind === 'loading') {
    return <LoadingRows label="Duke ngarkuar mostrën…" />
  }
  if (load.kind === 'error') {
    return (
      <section className="stack">
        <Link to="/staff/samples">← Mostrat</Link>
        <Alert kind="error">{load.message}</Alert>
      </section>
    )
  }

  const { sample, processes } = load
  const status = sampleStatus(sample.status)
  const registeredNotice = fromState.registered && !notice ? `Mostra u regjistrua. Barkodi: ${sample.barcode}` : null
  const technicianName = (employeeId: number) =>
    technicians.find((t) => t.employeeId === employeeId)?.fullName ?? `ID ${employeeId}`

  const canReceive = sample.status === 'Collected' && can(role, sampleRoles.receive)
  const canComplete = sample.status === 'Processing' && can(role, sampleRoles.close)
  const canCancel = ['Collected', 'Received', 'Processing'].includes(sample.status) && can(role, sampleRoles.close)
  const canCancelProcesses = can(role, sampleRoles.assign)

  return (
    <section className="stack stack-lg">
      <header className="page-header">
        <Link to="/staff/samples">← Mostrat</Link>
        <h1 className="page-title">Mostra {sample.barcode}</h1>
      </header>

      {registeredNotice && <Alert kind="success">{registeredNotice}</Alert>}
      {notice && <Alert kind="success">{notice}</Alert>}
      {actionError && <Alert kind="error">{actionError}</Alert>}

      <div className="card stack">
        <div className="cluster cluster-between">
          <p className="sample-barcode" aria-label={`Barkodi ${sample.barcode}`}>
            {sample.barcode}
          </p>
          <Link to={`/staff/samples/${sample.sampleId}/label`} className="btn btn-secondary">
            <PrintIcon />
            Printo etiketën
          </Link>
        </div>
        <dl className="sample-facts">
          <div>
            <dt>Statusi</dt>
            <dd>
              <span className={`badge ${status.badge}`}>{status.label}</span>
            </dd>
          </div>
          <div>
            <dt>Lloji i mostrës</dt>
            <dd>{sample.sampleType}</dd>
          </div>
          <div>
            <dt>Mbledhur më</dt>
            <dd>{formatDateTime(sample.collectionDate)}</dd>
          </div>
          <div>
            <dt>Pacienti</dt>
            <dd>
              {fromState.patientName ? `${fromState.patientName} (ID ${sample.patientId})` : `ID ${sample.patientId}`}
            </dd>
          </div>
        </dl>

        {(canReceive || canComplete || canCancel) && (
          <div className="cluster">
            {canReceive && (
              <button
                type="button"
                className="btn btn-primary"
                disabled={busy}
                onClick={() => void run(() => receiveSample(sample.sampleId), 'Mostra u pranua.')}
              >
                Prano mostrën
              </button>
            )}
            {canComplete && (
              <button
                type="button"
                className="btn btn-secondary"
                disabled={busy}
                onClick={() =>
                  void run(() => completeSample(sample.sampleId), 'Mostra u përfundua.', 'Ta përfundoj mostrën?')
                }
              >
                Përfundo
              </button>
            )}
            {canCancel && (
              <button
                type="button"
                className="btn btn-danger"
                disabled={busy}
                onClick={() =>
                  void run(
                    () => cancelSample(sample.sampleId),
                    'Mostra u anulua.',
                    'Ta anuloj mostrën? Proceset e hapura pa rezultat anulohen bashkë me të.',
                  )
                }
              >
                Anulo
              </button>
            )}
          </div>
        )}
      </div>

      <section className="card stack" aria-labelledby="processes-title">
        <h2 id="processes-title" className="card-title">
          Analizat e caktuara
        </h2>
        {processes.length === 0 ? (
          <p className="muted" role="status">
            Asnjë analizë nuk është caktuar për këtë mostër.
          </p>
        ) : (
          <div className="table-wrap table-cards-wrap">
            <table className="table table-cards">
              <thead>
                <tr>
                  <th scope="col">Analiza</th>
                  <th scope="col">Tekniku</th>
                  <th scope="col">Statusi i procesit</th>
                  <th scope="col">Rezultati</th>
                  {canCancelProcesses && (
                    <th scope="col" className="actions">
                      <span className="visually-hidden">Veprime</span>
                    </th>
                  )}
                </tr>
              </thead>
              <tbody>
                {processes.map((p) => {
                  const ps = processStatus(p.status)
                  const rs = p.resultStatus ? resultStatus(p.resultStatus) : null
                  return (
                    <tr key={p.processId}>
                      <td data-label="Analiza">
                        <span className="sample-code">{p.analysisTypeCode}</span> {p.analysisTypeName}
                      </td>
                      <td data-label="Tekniku">{technicianName(p.employeeId)}</td>
                      <td data-label="Statusi i procesit">
                        <span className={`badge ${ps.badge}`}>{ps.label}</span>
                      </td>
                      <td data-label="Rezultati">{rs ? <span className={`badge ${rs.badge}`}>{rs.label}</span> : '—'}</td>
                      {canCancelProcesses && (
                        <td className="actions">
                          {(p.status === 'Assigned' || p.status === 'Processing') && (
                            <button
                              type="button"
                              className="btn btn-ghost btn-sm"
                              disabled={busy}
                              onClick={() =>
                                void run(
                                  () => cancelProcess(p.processId),
                                  'Procesi u anulua.',
                                  `Ta anuloj procesin e analizës ${p.analysisTypeCode}?`,
                                )
                              }
                            >
                              Anulo procesin
                            </button>
                          )}
                        </td>
                      )}
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {can(role, sampleRoles.assign) && (
        <AssignPanel
          sample={sample}
          processes={processes}
          technicians={technicians}
          onAssigned={() => {
            setNotice('Analiza u caktua.')
            setActionError(null)
            reload()
          }}
        />
      )}
    </section>
  )
}
