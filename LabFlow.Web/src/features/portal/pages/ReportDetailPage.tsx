import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { Alert, LoadingRows } from '../../../shared/feedback'
import { ArrowLeftIcon, LogoMark, PrintIcon } from '../../../shared/icons'
import { usePageTitle } from '../../../shared/usePageTitle'
import { formatDateTime, getMyReport, getMyReports } from '../api'
import { clearSession, expiredState, getToken } from '../session'
import type { PortalReportDetail } from '../types'
import { buildTrend } from '../history/trend'
import '../portal.css'

type State = { kind: 'loading' } | { kind: 'notFound' } | { kind: 'error' } | { kind: 'ready'; report: PortalReportDetail }

const dash = (value: string | null | undefined) => (value && value.trim() !== '' ? value : '—')

/** One issued report with its results. */
export function ReportDetailPage() {
  const { id } = useParams()
  usePageTitle('Raporti')
  const navigate = useNavigate()
  const [loaded, setLoaded] = useState<{ id: string; state: State } | null>(null)
  const [history, setHistory] = useState<{ kind: 'loading' } | { kind: 'ready'; reports: PortalReportDetail[] }>({ kind: 'loading' })
  const reportId = Number(id)
  const validId = Number.isInteger(reportId) && reportId > 0
  const state: State = !validId
    ? { kind: 'notFound' }
    : loaded && loaded.id === id
      ? loaded.state
      : { kind: 'loading' }
  const readyReport = state.kind === 'ready' ? state.report : null

  useEffect(() => {
    if (!validId || id === undefined) return
    const setState = (next: State) => setLoaded({ id, state: next })
    const token = getToken()
    if (!token) {
      navigate('/portal/login', { replace: true, state: expiredState })
      return
    }
    const controller = new AbortController()
    getMyReport(reportId, token, controller.signal)
      .then((report) => setState({ kind: 'ready', report }))
      .catch((e: unknown) => {
        if (controller.signal.aborted) return
        if (e instanceof ApiError && e.status === 401) {
          clearSession()
          navigate('/portal/login', { replace: true, state: expiredState })
          return
        }
        setState({ kind: e instanceof ApiError && e.status === 404 ? 'notFound' : 'error' })
      })
    return () => controller.abort()
  }, [id, reportId, validId, navigate])

  useEffect(() => {
    if (!readyReport) return
    const token = getToken()
    if (!token) return
    const controller = new AbortController()
    getMyReports(token, controller.signal)
      .then((reports) => reports.filter((report) => report.status === 'Issued' && report.reportId !== readyReport.reportId).slice(0, 8))
      .then(async (reports) => {
        const details = await Promise.all(reports.map((report) => getMyReport(report.reportId, token, controller.signal).catch(() => null)))
        if (!controller.signal.aborted) setHistory({ kind: 'ready', reports: details.filter((report): report is PortalReportDetail => report !== null) })
      })
      .catch(() => { if (!controller.signal.aborted) setHistory({ kind: 'ready', reports: [] }) })
    return () => controller.abort()
  }, [readyReport])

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
            <div className="report-print">
              <button type="button" className="btn btn-primary" onClick={() => window.print()} aria-describedby="print-hint">
                <PrintIcon />
                Printo / Ruaj si PDF
              </button>
              <p id="print-hint" className="field-hint no-print">
                Zgjidh “Ruaj si PDF” te dialogu i printimit
              </p>
            </div>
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
                  <th scope="col" className="history-column">Historiku</th>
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
                    <td data-label="Vlera" className="report-value">{dash(result.value)} {result.unit && <small>{result.unit}</small>}</td>
                    <td data-label="Njësia">{dash(result.unit)}</td>
                    <td data-label="Intervali normal">{dash(result.normalRange)}</td>
                    <td data-label="Interpretimi">{dash(result.interpretation)}</td>
                    <td data-label="Historiku" className="history-column">{history.kind === 'loading' ? <span className="skeleton history-skeleton" /> : <ResultHistory result={result} issuedAt={state.report.issuedAt} reports={history.reports} />}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="report-note">Rezultatet duhet të interpretohen nga mjeku juaj.</p>
          <details className="report-help no-print">
            <summary>Si ta lexoj raportin</summary>
            <ul>
              <li>Vlera është rezultati i matjes; njësia tregon si matet.</li>
              <li>
                Intervali normal është referenca e laboratorit dhe mund të ndryshojë sipas moshës, gjinisë ose metodës.
              </li>
              <li>Vetëm mjeku e interpreton rezultatin.</li>
            </ul>
          </details>
          <p className="print-only report-footer">Raport i gjeneruar nga LabFlow</p>
        </article>
      )}
    </section>
  )
}

function ResultHistory({ result, issuedAt, reports }: { result: PortalReportDetail['results'][number]; issuedAt: string; reports: PortalReportDetail[] }) {
  const trend = buildTrend(result.analysisTypeCode, { value: result.value, normalRange: result.normalRange, issuedAt }, reports)
  if (trend.points.length < 2) return null
  const difference = trend.difference ?? 0
  const change = difference === 0 ? '→ pa ndryshim' : difference > 0 ? `↑ +${formatNumber(difference)}` : `↓ −${formatNumber(Math.abs(difference))}`
  return <div className="result-history"><p>Para: {trend.previous?.raw} · {formatDateTime(trend.previous?.issuedAt ?? null)}</p><p>{change}{trend.inRange === undefined ? '' : trend.inRange ? ' · brenda intervalit' : ' · jashtë intervalit'}</p><Sparkline points={trend.points} /></div>
}

function formatNumber(value: number) { return String(Number(value.toFixed(3))).replace('.', ',') }

function Sparkline({ points }: { points: { value: number; raw: string; issuedAt: string }[] }) {
  const values = points.map((point) => point.value)
  const min = Math.min(...values); const max = Math.max(...values); const spread = max - min || 1
  const plot = points.map((point, index) => `${index * (100 / Math.max(points.length - 1, 1))},${28 - ((point.value - min) / spread) * 24}`).join(' ')
  return <svg className="sparkline" viewBox="0 0 100 32" role="img" aria-label={points.map((point) => `${point.raw} më ${formatDateTime(point.issuedAt)}`).join(', ')}><polyline points={plot} fill="none" stroke="currentColor" strokeWidth="2" vectorEffect="non-scaling-stroke" /></svg>
}
