import { useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { Alert, EmptyState, LoadingRows } from '../../../shared/feedback'
import { usePageTitle } from '../../../shared/usePageTitle'
import { formatDateTime } from '../api'
import { filterHistory, formatDifference, groupResults, type AnalysisHistory, type HistorySort } from '../history/groupResults'
import { HistoryChart } from '../history/HistoryChart'
import { loadReportDetails, type LoadedDetails } from '../history/loadReportDetails'
import { clearSession, expiredState, getToken } from '../session'
import '../portal.css'

type State = { kind: 'loading' } | { kind: 'error' } | ({ kind: 'ready' } & LoadedDetails)

const dash = (value: string | null | undefined) => (value && value.trim() !== '' ? value : '—')
const day = (value: string) => formatDateTime(value).slice(0, 10)

/** The results of the newest reports grouped by analysis, with the change between values. No interpretation. */
export function HistoryPage() {
  usePageTitle('Historiku i analizave')
  const navigate = useNavigate()
  const [state, setState] = useState<State>({ kind: 'loading' })
  const [attempt, setAttempt] = useState(0)
  const [query, setQuery] = useState('')
  const [sort, setSort] = useState<HistorySort>('latest')

  useEffect(() => {
    const token = getToken()
    if (!token) {
      navigate('/portal/login', { replace: true, state: expiredState })
      return
    }
    const controller = new AbortController()
    loadReportDetails(token, controller.signal)
      .then((loaded) => {
        if (!controller.signal.aborted) setState({ kind: 'ready', ...loaded })
      })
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

  const groups = useMemo(() => (state.kind === 'ready' ? groupResults(state.reports) : []), [state])
  const shown = useMemo(() => filterHistory(groups, query, sort), [groups, query, sort])

  return (
    <section className="portal-page history-page">
      <header className="page-header">
        <div>
          <h1 className="page-title">Historiku i analizave</h1>
          <p className="page-subtitle">
            Krahasimi tregon vetëm ndryshimin e vlerave. Rezultatet duhet t’i interpretojë mjeku juaj.
          </p>
        </div>
      </header>

      {state.kind === 'loading' && <LoadingRows label="Duke ngarkuar historikun…" count={2} className="skeleton-card" />}

      {state.kind === 'error' && (
        <div className="stack">
          <Alert kind="error">Gabim në lidhje me serverin. Provoni përsëri.</Alert>
          <div>
            <button
              type="button"
              className="btn btn-secondary"
              onClick={() => {
                setState({ kind: 'loading' })
                setAttempt((n) => n + 1)
              }}
            >
              Provo përsëri
            </button>
          </div>
        </div>
      )}

      {state.kind === 'ready' && state.failed > 0 && <Alert kind="info">Disa raporte s’u ngarkuan.</Alert>}

      {state.kind === 'ready' && groups.length === 0 && (
        <EmptyState title="Nuk ka ende rezultate për t’u krahasuar.">
          <p>Historiku shfaqet pasi laboratori të lëshojë raporte.</p>
        </EmptyState>
      )}

      {state.kind === 'ready' && groups.length > 0 && (
        <>
          <div className="filter-bar">
            <div className="field">
              <label htmlFor="history-search">Kërko analizën</label>
              <input
                id="history-search"
                className="input"
                type="search"
                placeholder="Emri ose kodi"
                value={query}
                onChange={(e) => setQuery(e.target.value)}
              />
            </div>
            <div className="field">
              <label htmlFor="history-sort">Rendit</label>
              <select id="history-sort" className="input" value={sort} onChange={(e) => setSort(e.target.value as HistorySort)}>
                <option value="latest">Më e fundit</option>
                <option value="name">Sipas emrit</option>
              </select>
            </div>
          </div>
          <p className="list-summary" role="status">
            U shfaqën {shown.length} nga {groups.length} analiza
          </p>
          {shown.length === 0 ? (
            <EmptyState title="Asnjë analizë nuk përputhet me kërkimin." />
          ) : (
            <ul className="history-list">
              {shown.map((group) => (
                <li key={group.code}>
                  <HistoryCard group={group} />
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </section>
  )
}

function HistoryCard({ group }: { group: AnalysisHistory }) {
  const titleId = `history-${group.code}`
  const { latest } = group
  return (
    <article className="card history-card" aria-labelledby={titleId}>
      <header className="card-header">
        <h2 id={titleId} className="card-title">
          {group.name} <span className="code">{group.code}</span>
        </h2>
        {group.inRange !== undefined && (
          <span className="badge badge-neutral">{group.inRange ? 'Brenda intervalit' : 'Jashtë intervalit'}</span>
        )}
      </header>
      <div className="history-summary">
        <p className="history-latest">
          <span className="history-latest-value">
            {latest.value}
            {latest.unit && <small> {latest.unit}</small>}
          </span>
          <span className="muted">Vlera e fundit · {day(latest.issuedAt)}</span>
        </p>
        {group.difference !== undefined && group.previous && (
          <p className="history-change">
            {formatDifference(group.difference)} nga {day(group.previous.issuedAt)}
          </p>
        )}
      </div>
      {group.numericEntries.length >= 2 && <HistoryChart name={group.name} entries={group.numericEntries} />}
      <div className="table-wrap">
        <table className="table history-table">
          <caption className="visually-hidden">{group.name}: të gjitha vlerat</caption>
          <thead>
            <tr>
              <th scope="col">Data</th>
              <th scope="col">Vlera</th>
              <th scope="col">Njësia</th>
              <th scope="col">Intervali normal</th>
            </tr>
          </thead>
          <tbody>
            {[...group.entries].reverse().map((entry, index) => (
              <tr key={`${entry.reportId}-${index}`}>
                <td>{day(entry.issuedAt)}</td>
                <td className="num">{entry.value}</td>
                <td>{dash(entry.unit)}</td>
                <td>{dash(entry.normalRange)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </article>
  )
}
