import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { formatDateTime, getMyReport } from '../api'
import { clearSession, expiredState, getToken } from '../session'
import type { PortalReportDetail } from '../types'
import '../portal.css'

type State = { kind: 'loading' } | { kind: 'notFound' } | { kind: 'error' } | { kind: 'ready'; report: PortalReportDetail }

const dash = (value: string | null | undefined) => (value && value.trim() !== '' ? value : '—')

/** One issued report with its results. */
export function ReportDetailPage() {
  const { id } = useParams()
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
    <section className="portal">
      <p className="no-print">
        <Link to="/portal/reports">Kthehu te raportet</Link>
      </p>
      {state.kind === 'loading' && <p role="status">Duke ngarkuar raportin…</p>}
      {state.kind === 'notFound' && (
        <p className="portal-error" role="alert">
          Raporti nuk u gjet.
        </p>
      )}
      {state.kind === 'error' && (
        <p className="portal-error" role="alert">
          Gabim në lidhje me serverin. Provoni përsëri.
        </p>
      )}
      {state.kind === 'ready' && (
        <>
          <div className="portal-heading">
            <h1>Raporti {state.report.reportNumber}</h1>
            <button type="button" onClick={() => window.print()}>
              Printo
            </button>
          </div>
          <p>Data e lëshimit: {formatDateTime(state.report.issuedAt)}</p>
          <div className="table-wrap">
            <table className="portal-table">
              <thead>
                <tr>
                  <th scope="col">Analiza</th>
                  <th scope="col">Rezultati</th>
                  <th scope="col">Vlerat normale</th>
                  <th scope="col">Interpretimi</th>
                </tr>
              </thead>
              <tbody>
                {state.report.results.map((result, index) => (
                  <tr key={`${result.analysisTypeCode}-${index}`}>
                    <td>
                      {result.analysisTypeName}
                      <br />
                      <small className="code">{result.analysisTypeCode}</small>
                    </td>
                    <td>{result.unit ? `${dash(result.value)} ${result.unit}` : dash(result.value)}</td>
                    <td>{dash(result.normalRange)}</td>
                    <td>{dash(result.interpretation)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="portal-note">Rezultatet duhet të interpretohen nga mjeku juaj.</p>
        </>
      )}
    </section>
  )
}
