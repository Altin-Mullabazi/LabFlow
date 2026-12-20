import type { MonthBucket } from './stats'

export function MonthlyChart({ buckets }: { buckets: MonthBucket[] }) {
  const max = Math.max(...buckets.map((bucket) => bucket.count), 1)
  if (!buckets.some((bucket) => bucket.count)) return <section className="card overview-section"><h2 className="card-title">Kërkesat sipas muajve</h2><p className="muted">Nuk ka kërkesa për t’u shfaqur.</p></section>
  return <section className="card overview-section" aria-labelledby="monthly-chart-title"><h2 id="monthly-chart-title" className="card-title">Kërkesat sipas muajve</h2>
    <div className="monthly-chart" aria-label={buckets.map((bucket) => `${bucket.label}: ${bucket.count}`).join(', ')}>{buckets.map((bucket) => <div className="chart-column" key={bucket.key}><span>{bucket.count}</span><i style={{ height: `${Math.max(8, (bucket.count / max) * 100)}%` }} /><small>{bucket.label}</small></div>)}</div>
    <table className="visually-hidden"><caption>Kërkesat sipas muajve</caption><tbody>{buckets.map((bucket) => <tr key={bucket.key}><th>{bucket.label}</th><td>{bucket.count}</td></tr>)}</tbody></table>
  </section>
}
