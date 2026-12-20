import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { Alert, EmptyState, LoadingRows } from '../../../shared/feedback'
import { InfoIcon, RefreshIcon } from '../../../shared/icons'
import { usePageTitle } from '../../../shared/usePageTitle'
import { formatDateTime, getMyRequests } from '../api'
import { ProgressStepper } from '../ProgressStepper'
import { clearSession, expiredState, getToken } from '../session'
import { StatusBadge } from '../StatusBadge'
import { analysisStatusLabel, analysisSteps, requestStatusLabel } from '../statusLabels'
import type { PortalRequestedAnalysis, PortalRequestSummary } from '../types'
import '../portal.css'

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'ready'; requests: PortalRequestSummary[] }

const stepLabels = analysisSteps.map((s) => analysisStatusLabel(s).label)

/** The analysis requests of the signed-in patient, newest first, with the progress of each analysis. */
export function RequestsPage() {
  usePageTitle('Analizat e mia')
  const navigate = useNavigate()
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    const token = getToken()
    if (!token) {
      navigate('/portal/login', { replace: true, state: expiredState })
      return
    }
    const controller = new AbortController()
    getMyRequests(token, controller.signal)
      .then((requests) => setState({ kind: 'ready', requests }))
      .catch((e: unknown) => {
        if (controller.signal.aborted) return
        if (e instanceof ApiError && e.status === 401) {
          clearSession()
          navigate('/portal/login', { replace: true, state: expiredState })
          return
        }
        setState({ kind: 'error' })
      })
    return () => controller.abort()
  }, [navigate, attempt])

  function reload() {
    setState({ kind: 'loading' })
    setAttempt((n) => n + 1)
  }

  return (
    <section className="portal-page">
      <header className="page-header">
        <div>
          <h1 className="page-title">Analizat e mia</h1>
          <p className="page-subtitle">Ndiq ecurinë e analizave të kërkuara</p>
        </div>
        <button type="button" className="btn btn-secondary" onClick={reload} disabled={state.kind === 'loading'}>
          <RefreshIcon />
          Rifresko
        </button>
      </header>

      {state.kind === 'loading' && <LoadingRows label="Duke ngarkuar analizat…" count={2} className="skeleton-card" />}

      {state.kind === 'error' && (
        <div className="stack">
          <Alert kind="error">Gabim në lidhje me serverin. Provoni përsëri.</Alert>
          <div>
            <button type="button" className="btn btn-secondary" onClick={reload}>
              Provo përsëri
            </button>
          </div>
        </div>
      )}

      {state.kind === 'ready' && state.requests.length === 0 && (
        <EmptyState title="Nuk keni kërkesa për analiza.">
          <p>Kërkesat që regjistron laboratori për ju do të shfaqen këtu.</p>
        </EmptyState>
      )}

      {state.kind === 'ready' && state.requests.length > 0 && (
        <ul className="request-list">
          {state.requests.map((request) => (
            <li key={request.requestId}>
              <RequestCard request={request} />
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

function RequestCard({ request }: { request: PortalRequestSummary }) {
  const titleId = `request-${request.requestId}`
  const allCompleted = request.analyses.length > 0 && request.analyses.every((a) => a.status === 'Completed')
  return (
    <article className="card request-card" aria-labelledby={titleId}>
      <header className="card-header">
        <div>
          <h2 id={titleId} className="card-title">
            Kërkesa nr. {request.requestId}
          </h2>
          <p className="muted request-date">{formatDateTime(request.requestDate)}</p>
        </div>
        <StatusBadge status={requestStatusLabel(request.status)} />
      </header>
      <ul className="analysis-list">
        {request.analyses.map((analysis, index) => (
          <li key={`${analysis.analysisTypeCode}-${index}`} className="analysis-item">
            <AnalysisRow analysis={analysis} />
          </li>
        ))}
      </ul>
      {allCompleted && (
        <p className="request-note">
          <InfoIcon />
          <span>
            Raporti do të shfaqet te <Link to="/portal/reports">Raportet e mia</Link> sapo ta lëshojë laboratori.
          </span>
        </p>
      )}
    </article>
  )
}

function AnalysisRow({ analysis }: { analysis: PortalRequestedAnalysis }) {
  const status = analysisStatusLabel(analysis.status)
  const stepIndex = analysisSteps.indexOf(analysis.status as (typeof analysisSteps)[number])
  // A completed analysis has all four steps done; an unknown status shows only its badge.
  const current = analysis.status === 'Completed' ? analysisSteps.length : stepIndex
  return (
    <>
      <div className="analysis-head">
        <p className="analysis-name">
          {analysis.analysisTypeName} <span className="code">{analysis.analysisTypeCode}</span>
        </p>
        <StatusBadge status={status} />
      </div>
      {analysis.status !== 'Cancelled' && stepIndex >= 0 && (
        <ProgressStepper steps={stepLabels} current={current} label={`Ecuria: ${analysis.analysisTypeName}`} />
      )}
    </>
  )
}
