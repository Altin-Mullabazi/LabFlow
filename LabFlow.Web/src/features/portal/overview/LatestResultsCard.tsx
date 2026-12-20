import { useEffect, useState } from 'react'
import { Link } from 'react-router'
import { Alert, LoadingRows } from '../../../shared/feedback'
import { formatDateTime, getMyReport } from '../api'
import { getToken } from '../session'
import { newestIssued } from './stats'
import type { PortalReportDetail, ReportSummary } from '../types'

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'ready'; report: PortalReportDetail }

const dash = (value: string | null | undefined) => (value && value.trim() !== '' ? value : '—')

/**
 * The results of the newest issued report. Loads its detail on its own, so a failure here leaves the rest of the
 * overview intact. Not shown when there is no issued report.
 */
export function LatestResultsCard({ reports }: { reports: ReportSummary[] }) {
  const latest = newestIssued(reports)
  const latestId = latest?.reportId
  const [loaded, setLoaded] = useState<{ id: number; state: State } | null>(null)
  const [attempt, setAttempt] = useState(0)
  const state: State = loaded && loaded.id === latestId ? loaded.state : { kind: 'loading' }

  useEffect(() => {
    if (latestId === undefined) return
    const token = getToken()
    if (!token) return
    const controller = new AbortController()
    getMyReport(latestId, token, controller.signal)
      .then((report) => setLoaded({ id: latestId, state: { kind: 'ready', report } }))
      .catch(() => {
        if (!controller.signal.aborted) setLoaded({ id: latestId, state: { kind: 'error' } })
      })
    return () => controller.abort()
  }, [latestId, attempt])

  if (!latest) return null

  return (
    <section className="card overview-section latest-results" aria-labelledby="latest-results-title">
      <div className="card-header">
        <div>
          <h2 id="latest-results-title" className="card-title">
            Rezultatet e fundit
          </h2>
          <p className="muted">
            Raporti {latest.reportNumber} · {formatDateTime(latest.issuedAt)}
          </p>
        </div>
        <Link to="/portal/history">Historiku i analizave</Link>
      </div>
      {state.kind === 'loading' && <LoadingRows label="Duke ngarkuar rezultatet e fundit…" count={2} />}
      {state.kind === 'error' && (
        <div className="stack stack-sm">
          <Alert kind="error">Rezultatet e fundit nuk u ngarkuan.</Alert>
          <div>
            <button
              type="button"
              className="btn btn-secondary btn-sm"
              onClick={() => {
                setLoaded(null)
                setAttempt((n) => n + 1)
              }}
            >
              Provo përsëri
            </button>
          </div>
        </div>
      )}
      {state.kind === 'ready' && (
        <>
          <div className="table-wrap">
            <table className="table">
              <thead>
                <tr>
                  <th scope="col">Analiza</th>
                  <th scope="col">Vlera</th>
                  <th scope="col">Intervali normal</th>
                </tr>
              </thead>
              <tbody>
                {state.report.results.map((result, index) => (
                  <tr key={`${result.analysisTypeCode}-${index}`}>
                    <td>
                      {result.analysisTypeName} <span className="code">{result.analysisTypeCode}</span>
                    </td>
                    <td className="num">
                      {dash(result.value)}
                      {result.unit ? ` ${result.unit}` : ''}
                    </td>
                    <td>{dash(result.normalRange)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="latest-results-link">
            <Link to={`/portal/reports/${latest.reportId}`}>Hap raportin e plotë</Link>
          </p>
        </>
      )}
    </section>
  )
}
