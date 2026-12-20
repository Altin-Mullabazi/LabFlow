import { useEffect, useState, type FormEvent } from 'react'
import { ApiError } from '../../../shared/api/client'
import { Alert, LoadingRows } from '../../../shared/feedback'
import { assignAnalysis, getRequest, listOpenRequests } from './api'
import { isAbort, useStaffErrorHandler } from './errors'
import { priorityLabel, requestedAnalysisStatusLabel } from './statusLabels'
import { assignableSampleStatuses, assignableStatuses, pickCandidates, type Candidates } from './candidates'
import type { ProcessSummary, RequestedAnalysisDetail, SampleDetail, TechnicianItem } from './types'

/** The message for a failed assignment; 409 and 422 say why. */
function assignErrorMessage(error: unknown, fallback: (e: unknown) => string | null): string | null {
  if (error instanceof ApiError && error.status === 409) {
    if (error.title === 'Concurrent change') return 'Të dhënat ndryshuan. Rifreskoni faqen dhe provoni përsëri.'
    if (/already has an open process/i.test(error.detail ?? '')) return 'Kjo analizë tashmë ka proces të hapur.'
  }
  if (error instanceof ApiError && error.status === 422) {
    return error.detail ? `Analiza nuk mund të caktohet: ${error.detail}` : 'Analiza nuk mund të caktohet në gjendjen aktuale.'
  }
  return fallback(error)
}

type Load =
  | { kind: 'loading' }
  | { kind: 'error'; message: string }
  | { kind: 'ready'; analyses: RequestedAnalysisDetail[] }

/** "Cakto analizë": assigns an open requested analysis of the sample's patient to an active technician. */
export function AssignPanel({
  sample,
  processes,
  technicians,
  onAssigned,
}: {
  sample: SampleDetail
  processes: ProcessSummary[]
  technicians: TechnicianItem[]
  onAssigned: () => void
}) {
  const handleError = useStaffErrorHandler()
  const active = assignableSampleStatuses.includes(sample.status)
  const [load, setLoad] = useState<Load>({ kind: 'loading' })
  const [analysisId, setAnalysisId] = useState('')
  const [technicianId, setTechnicianId] = useState('')
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [version, setVersion] = useState(0)

  useEffect(() => {
    if (!active) return
    const controller = new AbortController()
    listOpenRequests(sample.patientId, controller.signal)
      .then((requests) => {
        // Only requests that still have an assignable analysis need their details (the types).
        const wanted = requests.filter((r) => r.analyses.some((a) => assignableStatuses.includes(a.status)))
        return Promise.all(wanted.map((r) => getRequest(r.requestId, controller.signal)))
      })
      .then((details) => setLoad({ kind: 'ready', analyses: details.flatMap((d) => d.analyses) }))
      .catch((e: unknown) => {
        if (isAbort(e)) return
        const message = handleError(e)
        if (message !== null) setLoad({ kind: 'error', message })
      })
    return () => controller.abort()
  }, [active, sample.patientId, version, processes, handleError])

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    if (!analysisId || !technicianId) {
      setError('Zgjidhni analizën dhe teknikun.')
      return
    }
    setPending(true)
    setError(null)
    try {
      await assignAnalysis(sample.sampleId, Number(analysisId), Number(technicianId))
      setAnalysisId('')
      setVersion((v) => v + 1)
      onAssigned()
    } catch (e) {
      const message = assignErrorMessage(e, handleError)
      if (message !== null) setError(message)
    } finally {
      setPending(false)
    }
  }

  return (
    <section className="card stack" aria-labelledby="assign-title">
      <h2 id="assign-title" className="card-title">
        Cakto analizë
      </h2>
      {!active && (
        <p className="muted">Analizat caktohen vetëm kur mostra është e pranuar ose në procesim.</p>
      )}
      {active && load.kind === 'loading' && <LoadingRows label="Duke ngarkuar analizat e kërkuara…" count={2} />}
      {active && load.kind === 'error' && <Alert kind="error">{load.message}</Alert>}
      {active && load.kind === 'ready' && (
        <AssignForm
          candidates={pickCandidates(load.analyses, sample.sampleType, processes)}
          sampleType={sample.sampleType}
          technicians={technicians}
          analysisId={analysisId}
          technicianId={technicianId}
          pending={pending}
          onAnalysis={setAnalysisId}
          onTechnician={setTechnicianId}
          onSubmit={onSubmit}
        />
      )}
      {error && <Alert kind="error">{error}</Alert>}
    </section>
  )
}

function AssignForm(props: {
  candidates: Candidates
  sampleType: string
  technicians: TechnicianItem[]
  analysisId: string
  technicianId: string
  pending: boolean
  onAnalysis: (value: string) => void
  onTechnician: (value: string) => void
  onSubmit: (event: FormEvent) => void
}) {
  const { candidates, sampleType, technicians } = props
  return (
    <div className="stack">
      <p className="field-hint" data-testid="assign-explanation">
        Shfaqen vetëm analizat e kërkesave të hapura të pacientit me status “E kërkuar” ose “Mostra e pranuar” që
        kërkojnë mostër të llojit “{sampleType}”.
        {candidates.otherType > 0 && ` ${candidates.otherType} analiza të tjera kërkojnë lloj tjetër mostre.`}
        {candidates.alreadyAssigned > 0 && ` ${candidates.alreadyAssigned} kanë tashmë proces të hapur në këtë mostër.`}
      </p>
      {candidates.matching.length === 0 ? (
        <p role="status">Nuk ka analiza për t’u caktuar në këtë mostër.</p>
      ) : (
        <form className="stack" onSubmit={props.onSubmit} noValidate>
          <div className="field">
            <label htmlFor="assign-analysis">Analiza</label>
            <select
              id="assign-analysis"
              className="input"
              required
              value={props.analysisId}
              onChange={(e) => props.onAnalysis(e.target.value)}
            >
              <option value="">Zgjidhni analizën</option>
              {candidates.matching.map((a) => (
                <option key={a.requestedAnalysisId} value={a.requestedAnalysisId}>
                  {a.code} – {a.name} ({priorityLabel(a.priority)}, {requestedAnalysisStatusLabel(a.status)})
                </option>
              ))}
            </select>
          </div>
          <div className="field">
            <label htmlFor="assign-technician">Tekniku</label>
            <select
              id="assign-technician"
              className="input"
              required
              value={props.technicianId}
              onChange={(e) => props.onTechnician(e.target.value)}
            >
              <option value="">Zgjidhni teknikun</option>
              {technicians.map((t) => (
                <option key={t.employeeId} value={t.employeeId}>
                  {t.specialization ? `${t.fullName} – ${t.specialization}` : t.fullName}
                </option>
              ))}
            </select>
            {technicians.length === 0 && <p className="field-hint">Nuk ka teknikë aktivë.</p>}
          </div>
          <div>
            <button type="submit" className="btn btn-primary" disabled={props.pending}>
              {props.pending ? 'Duke caktuar…' : 'Cakto'}
            </button>
          </div>
        </form>
      )}
    </div>
  )
}
