import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { formatDateTime, getMyReports } from '../api'
import { clearSession, expiredState, getToken } from '../session'
import type { ReportSummary } from '../types'
import '../portal.css'

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'ready'; reports: ReportSummary[] }

/** The issued reports of the signed-in patient, newest first. */
export function ReportsPage() {
  const navigate = useNavigate()
  const [state, setState] = useState<State>({ kind: 'loading' })

  useEffect(() => {
    const token = getToken()
    if (!token) {
      navigate('/portal', { replace: true, state: expiredState })
      return
    }
    const controller = new AbortController()
    getMyReports(token, controller.signal)
      .then((reports) => setState({ kind: 'ready', reports }))
      .catch((e: unknown) => {
        if (controller.signal.aborted) return
        if (e instanceof ApiError && e.status === 401) {
          clearSession()
          navigate('/portal', { replace: true, state: expiredState })
          return
        }
        setState({ kind: 'error' })
      })
    return () => controller.abort()
  }, [navigate])

  function logOut() {
    clearSession()
    navigate('/portal', { replace: true })
  }

  return (
    <section className="portal">
      <div className="portal-heading">
        <h1>Raportet e mia</h1>
        <button type="button" onClick={logOut}>
          Dil
        </button>
      </div>
      {state.kind === 'loading' && <p role="status">Duke ngarkuar raportet…</p>}
      {state.kind === 'error' && (
        <p className="portal-error" role="alert">
          Gabim në lidhje me serverin. Provoni përsëri.
        </p>
      )}
      {state.kind === 'ready' && state.reports.length === 0 && <p role="status">Nuk keni raporte të gatshme.</p>}
      {state.kind === 'ready' && state.reports.length > 0 && (
        <div className="table-wrap">
          <table className="portal-table">
            <thead>
              <tr>
                <th scope="col">Numri i raportit</th>
                <th scope="col">Data e lëshimit</th>
                <th scope="col">
                  <span className="visually-hidden">Veprime</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {state.reports.map((report) => (
                <tr key={report.reportId}>
                  <td>{report.reportNumber}</td>
                  <td>{formatDateTime(report.issuedAt)}</td>
                  <td>
                    <Link to={`/portal/reports/${report.reportId}`}>Shiko</Link>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
