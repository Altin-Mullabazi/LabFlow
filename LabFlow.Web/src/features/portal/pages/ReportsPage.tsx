import { useEffect, useMemo, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { Alert, EmptyState, LoadingRows } from '../../../shared/feedback'
import { RefreshIcon } from '../../../shared/icons'
import { usePageTitle } from '../../../shared/usePageTitle'
import { formatDateTime, getMyReports } from '../api'
import { emptyReportFilter, filterReports, isFiltered, reportYears, type ReportFilter, type ReportOrder } from '../reportFilters'
import { clearSession, expiredState, getToken } from '../session'
import type { ReportSummary } from '../types'
import '../portal.css'

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'ready'; reports: ReportSummary[] }

/** The issued reports of the signed-in patient, newest first. */
export function ReportsPage() {
  usePageTitle('Raportet e mia')
  const navigate = useNavigate()
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [attempt, setAttempt] = useState(0)
  const [filter, setFilter] = useState<ReportFilter>(emptyReportFilter)
  const all = state.kind === 'ready' ? state.reports : null
  const years = useMemo(() => (all ? reportYears(all) : []), [all])
  const shown = useMemo(() => (all ? filterReports(all, filter) : []), [all, filter])
  const update = (change: Partial<ReportFilter>) => setFilter((current) => ({ ...current, ...change }))

  useEffect(() => {
    const token = getToken()
    if (!token) {
      navigate('/portal/login', { replace: true, state: expiredState })
      return
    }
    const controller = new AbortController()
    getMyReports(token, controller.signal)
      .then((reports) => setState({ kind: 'ready', reports }))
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

  function retry() {
    setState({ kind: 'loading' })
    setAttempt((n) => n + 1)
  }

  return (
    <section className="portal-page">
      <header className="page-header">
        <div>
          <h1 className="page-title">Raportet e mia</h1>
          <p className="page-subtitle">Raportet e lëshuara nga laboratori</p>
        </div>
      </header>

      {state.kind === 'loading' && <LoadingRows label="Duke ngarkuar raportet…" />}

      {state.kind === 'error' && (
        <div className="stack">
          <Alert kind="error">Gabim në lidhje me serverin. Provoni përsëri.</Alert>
          <div>
            <button type="button" className="btn btn-secondary" onClick={retry}>
              <RefreshIcon />
              Provo përsëri
            </button>
          </div>
        </div>
      )}

      {state.kind === 'ready' && state.reports.length === 0 && (
        <EmptyState title="Nuk keni raporte të gatshme.">
          <p>Raporti shfaqet këtu pasi laboratori ta lëshojë; do të merrni SMS.</p>
          <Link to="/portal/requests">Shiko analizat e mia</Link>
        </EmptyState>
      )}

      {state.kind === 'ready' && state.reports.length > 0 && (
        <>
          <div className="filter-bar">
            <div className="field">
              <label htmlFor="report-search">Kërko sipas numrit të raportit</label>
              <input
                id="report-search"
                className="input"
                type="search"
                placeholder="p.sh. RPT-2026"
                value={filter.query}
                onChange={(e) => update({ query: e.target.value })}
              />
            </div>
            <div className="field">
              <label htmlFor="report-year">Viti</label>
              <select id="report-year" className="input" value={filter.year} onChange={(e) => update({ year: e.target.value })}>
                <option value="">Të gjitha vitet</option>
                {years.map((year) => (
                  <option key={year} value={year}>
                    {year}
                  </option>
                ))}
              </select>
            </div>
            <div className="field">
              <label htmlFor="report-order">Rendit</label>
              <select
                id="report-order"
                className="input"
                value={filter.order}
                onChange={(e) => update({ order: e.target.value as ReportOrder })}
              >
                <option value="newest">Më i fundit</option>
                <option value="oldest">Më i vjetri</option>
              </select>
            </div>
            {isFiltered(filter) && (
              <button type="button" className="btn btn-ghost" onClick={() => setFilter(emptyReportFilter)}>
                Pastro filtrat
              </button>
            )}
          </div>
          <p className="list-summary" role="status">
            U shfaqën {shown.length} nga {state.reports.length} raporte
          </p>
          {shown.length === 0 ? (
            <EmptyState title="Asnjë raport nuk përputhet me kërkimin." />
          ) : (
          <div className="table-wrap table-cards-wrap">
          <table className="table table-cards">
            <thead>
              <tr>
                <th scope="col">Numri i raportit</th>
                <th scope="col">Data e lëshimit</th>
                <th scope="col" className="actions">
                  <span className="visually-hidden">Veprime</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {shown.map((report) => (
                <tr key={report.reportId}>
                  <td data-label="Numri i raportit" className="report-number">
                    {report.reportNumber}
                  </td>
                  <td data-label="Data e lëshimit">{formatDateTime(report.issuedAt)}</td>
                  <td className="actions">
                    <Link to={`/portal/reports/${report.reportId}`} className="btn btn-secondary btn-sm">
                      Shiko
                    </Link>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          </div>
          )}
        </>
      )}
    </section>
  )
}
