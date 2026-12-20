import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { Alert, LoadingRows } from '../../../shared/feedback'
import { ArrowLeftIcon, LogoMark, PrintIcon } from '../../../shared/icons'
import { usePageTitle } from '../../../shared/usePageTitle'
import { formatDateTime, getMyReport } from '../api'
import { clearSession, expiredState, getToken } from '../session'
import type { PortalReportDetail } from '../types'
import '../portal.css'

type State = { kind: 'loading' } | { kind: 'notFound' } | { kind: 'error' } | { kind: 'ready'; report: PortalReportDetail }

const dash = (value: string | null | undefined) => (value && value.trim() !== '' ? value : '—')

/** One issued report with its results. */
export function ReportDetailPage() {
  const { id } = useParams()
  usePageTitle('Raporti')
  const navigate = useNavigate()
  const [loaded, setLoaded] = useState<{ id: string; state: State } | null>(null)
  const reportId = Number(id)
  const validId = Number.isInteger(reportId) && reportId > 0
  const state: State = !validId
    ? { kind: 'notFound' }
    : loaded && loaded.id === id
      ? loaded.state
      : { kind: 'loading' }

  useEffect(() => {
    if (!validId || id === undefined) return
    const setState = (next: State) => setLoaded({ id, state: next })
    const token = getToken()
    if (!token) {
      navigate('/portal', { replace: true, state: expiredState })
      return
    }
    const controller = new AbortController()
    getMyReport(reportId, token, controller.signal)
      .then((report) => setState({ kind: 'ready', report }))
      .catch((e: unknown) => {
        if (controller.signal.aborted) return
        if (e instanceof ApiError && e.status === 401) {
          clearSession()
          navigate('/portal', { replace: true, state: expiredState })
          return
        }
        setState({ kind: e instanceof ApiError && e.status === 404 ? 'notFound' : 'error' })
      })
    return () => controller.abort()
  }, [id, reportId, validId, navigate])

  return (
    <section className="portal-page">
      <p className="no-print report-back">
        <Link to="/portal/reports">
          <ArrowLeftIcon />
          Kthehu te raportet
        </Link>
      </p>
      {state.kind === 'loading' && <LoadingRows label="Duke ngarkuar raportin…" count={1} className="skeleton-card" />}
      {state.kind === 'notFound' && <Alert kind="error">Raporti nuk u gjet.</Alert>}
      {state.kind === 'error' && <Alert kind="error">Gabim në lidhje me serverin. Provoni përsëri.</Alert>}
      {state.kind === 'ready' && (
        <article className="card report-document" aria-labelledby="report-title">
          <header className="report-head">
            <div className="report-brand">
              <LogoMark className="report-logo" />
              <span>LabFlow</span>
            </div>
            <div className="report-meta">
              <p className="report-kind">Raport laboratorik</p>
              <h1 id="report-title" className="report-title">
                Raporti {state.report.reportNumber}
              </h1>
              <p className="muted">Data e lëshimit: {formatDateTime(state.report.issuedAt)}</p>
            </div>
            <button type="button" className="btn btn-primary" onClick={() => window.print()}>
              <PrintIcon />
              Printo
            </button>
          </header>
          <div className="table-wrap table-cards-wrap report-table-wrap">
            <table className="table table-cards report-table">
              <thead>
                <tr>
                  <th scope="col">Analiza</th>
                  <th scope="col">Vlera</th>
                  <th scope="col">Njësia</th>
                  <th scope="col">Intervali normal</th>
                  <th scope="col">Interpretimi</th>
                </tr>
              </thead>
              <tbody>
                {state.report.results.map((result, index) => (
                  <tr key={`${result.analysisTypeCode}-${index}`}>
                    <td data-label="Analiza">
                      <span className="report-analysis">
                        {result.analysisTypeName}
                        <small className="code">{result.analysisTypeCode}</small>
                      </span>
                    </td>
                    <td data-label="Vlera" className="report-value">
                      {dash(result.value)}
                    </td>
                    <td data-label="Njësia">{dash(result.unit)}</td>
                    <td data-label="Intervali normal">{dash(result.normalRange)}</td>
                    <td data-label="Interpretimi">{dash(result.interpretation)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="report-note">Rezultatet duhet të interpretohen nga mjeku juaj.</p>
          <p className="print-only report-footer">Raport i gjeneruar nga LabFlow</p>
        </article>
      )}
    </section>
  )
}
