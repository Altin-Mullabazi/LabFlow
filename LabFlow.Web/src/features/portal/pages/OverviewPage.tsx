import { useEffect, useMemo, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { Alert } from '../../../shared/feedback'
import { usePageTitle } from '../../../shared/usePageTitle'
import { formatDateTime, getMyReports, getMyRequests } from '../api'
import { clearSession, expiredState, getToken } from '../session'
import type { PortalRequestSummary, ReportSummary } from '../types'
import { ActivityTimeline } from '../overview/ActivityTimeline'
import { LatestResultsCard } from '../overview/LatestResultsCard'
import { MonthlyChart } from '../overview/MonthlyChart'
import { StatTile } from '../overview/StatTile'
import { StatusBar } from '../overview/StatusBar'
import { buildOverviewStats, groupActivities, mergeActivities, monthlyBuckets } from '../overview/stats'
import '../portal.css'

type State = { kind: 'loading' } | { kind: 'error' } | { kind: 'ready'; requests: PortalRequestSummary[]; reports: ReportSummary[] }

/** Clinical portal overview. All figures are calculated from the patient endpoints, never profile data. */
export function OverviewPage() {
  usePageTitle('Përmbledhje')
  const navigate = useNavigate()
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [attempt, setAttempt] = useState(0)
  const [visible, setVisible] = useState(10)

  useEffect(() => {
    const token = getToken()
    if (!token) { navigate('/portal/login', { replace: true, state: expiredState }); return }
    const controller = new AbortController()
    Promise.all([getMyRequests(token, controller.signal), getMyReports(token, controller.signal)])
      .then(([requests, reports]) => setState({ kind: 'ready', requests, reports }))
      .catch((error: unknown) => {
        if (controller.signal.aborted) return
        if (error instanceof ApiError && error.status === 401) { clearSession(); navigate('/portal/login', { replace: true, state: expiredState }); return }
        setState({ kind: 'error' })
      })
    return () => controller.abort()
  }, [attempt, navigate])

  const data = useMemo(() => state.kind === 'ready' ? {
    stats: buildOverviewStats(state.requests, state.reports),
    months: monthlyBuckets(state.requests),
    groups: groupActivities(mergeActivities(state.requests, state.reports)),
  } : null, [state])

  return <section className="portal-page overview-page">
    <header className="page-header"><div><p className="section-caption">PORTALI I PACIENTIT</p><h1 className="page-title">Përmbledhje</h1><p className="page-subtitle">Gjendja e raporteve dhe analizave tuaja laboratorike.</p></div></header>
    {state.kind === 'loading' && <div className="overview-skeleton" role="status" aria-label="Duke ngarkuar përmbledhjen"><span className="skeleton skeleton-card" /><span className="skeleton skeleton-card" /><span className="skeleton skeleton-card" /><span className="skeleton skeleton-card" /></div>}
    {state.kind === 'error' && <div className="stack"><Alert kind="error">Gabim në lidhje me serverin. Provoni përsëri.</Alert><div><button className="btn btn-secondary" type="button" onClick={() => { setState({ kind: 'loading' }); setAttempt((n) => n + 1) }}>Provo përsëri</button></div></div>}
    {data && <>
      <div className="stats-grid">
        <StatTile label="RAPORTE TË GATSHME" value={data.stats.issued.length} note={`I fundit: ${formatDateTime(data.stats.issued[0]?.issuedAt ?? null)}`} />
        <StatTile label="KËRKESA GJITHSEJ" value={data.stats.requests} note={`${data.stats.openRequests} të hapura`} />
        <StatTile label="ANALIZA NË PROCESIM" value={data.stats.processing} note={`${data.stats.waiting} në pritje, ${data.stats.inProgress} në procesim`} />
        <StatTile label="ANALIZA TË PËRFUNDUARA" value={data.stats.completed} note={`${data.stats.completedPercent}% e analizave jo të anuluara`} />
      </div>
      <LatestResultsCard reports={state.kind === 'ready' ? state.reports : []} />
      <div className="overview-charts"><StatusBar counts={data.stats.statusCounts} /><MonthlyChart buckets={data.months} /></div>
      <ActivityTimeline groups={data.groups} visible={visible} hasMore={data.groups.flatMap((group) => group.entries).length > visible} onMore={() => setVisible((count) => count + 10)} />
      <section className="card overview-section recent-reports" aria-labelledby="recent-reports-title"><div className="card-header"><h2 id="recent-reports-title" className="card-title">Raportet e fundit</h2><Link to="/portal/reports">Të gjitha raportet</Link></div>{data.stats.recentReports.length === 0 ? <p className="muted">Nuk ka raporte të lëshuara.</p> : <div className="table-wrap"><table className="table"><thead><tr><th>Raporti</th><th>Data e lëshimit</th><th><span className="visually-hidden">Veprim</span></th></tr></thead><tbody>{data.stats.recentReports.map((report) => <tr key={report.reportId}><td className="report-number">{report.reportNumber}</td><td>{formatDateTime(report.issuedAt)}</td><td className="actions"><Link to={`/portal/reports/${report.reportId}`}>Shiko</Link></td></tr>)}</tbody></table></div>}</section>
    </>}
  </section>
}
