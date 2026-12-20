import type { StatusCount } from './stats'
import { analysisStatusLabel } from '../statusLabels'

export function StatusBar({ counts }: { counts: StatusCount[] }) {
  const total = counts.reduce((sum, item) => sum + item.count, 0)
  return <section className="card overview-section" aria-labelledby="status-bar-title"><h2 id="status-bar-title" className="card-title">Analizat sipas statusit</h2>
    {total === 0 ? <p className="muted">Nuk ka analiza për t’u shfaqur.</p> : <>
      <div className="status-bar" aria-label={counts.map((item) => `${label(item.status)}: ${item.count}`).join(', ')}>{counts.filter((item) => item.count > 0).map((item) => <span key={item.status} className={`status-segment status-${item.status}`} style={{ width: `${(item.count / total) * 100}%` }} />)}</div>
      <ul className="status-legend">{counts.map((item) => <li key={item.status}><span className={`legend-marker status-${item.status}`} />{label(item.status)}: <strong>{item.count}</strong></li>)}</ul>
      <table className="visually-hidden"><caption>Statuset e analizave</caption><tbody>{counts.map((item) => <tr key={item.status}><th>{label(item.status)}</th><td>{item.count}</td></tr>)}</tbody></table>
    </>}
  </section>
}

function label(status: string) { return analysisStatusLabel(status).label }
