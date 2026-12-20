import { Link } from 'react-router'
import { formatDateTime } from '../api'
import { StatusBadge } from '../StatusBadge'
import { requestStatusLabel } from '../statusLabels'
import type { ActivityGroup } from './stats'

export function ActivityTimeline({ groups, visible, onMore, hasMore }: { groups: ActivityGroup[]; visible: number; onMore: () => void; hasMore: boolean }) {
  const entries = groups.flatMap((group) => group.entries.map((entry, index) => ({ entry, month: index === 0 ? group.month : '' }))).slice(0, visible)
  if (entries.length === 0) return <section className="card overview-section"><h2 className="card-title">Aktiviteti i fundit</h2><p className="muted">Nuk ka aktivitet ende.</p></section>
  return <section className="card overview-section" aria-labelledby="activity-title"><h2 id="activity-title" className="card-title">Aktiviteti i fundit</h2><div className="timeline">{entries.map((entry) => {
    const analysisText = entry.entry.analyses ? `${entry.entry.analyses.slice(0, 3).join(', ')}${entry.entry.analyses.length > 3 ? ` +${entry.entry.analyses.length - 3} të tjera` : ''}` : ''
    return <div key={`${entry.entry.kind}-${entry.entry.id}`}>{entry.month && <h3 className="timeline-month">{entry.month}</h3>}<article className="timeline-item"><span className="timeline-marker" /><time>{formatDateTime(entry.entry.at)}</time><div><strong>{entry.entry.title}</strong>{entry.entry.kind === 'request' ? <><StatusBadge status={requestStatusLabel(entry.entry.status)} /><p>{analysisText}</p><Link to="/portal/requests">Shiko ecurinë</Link></> : <><span className="badge badge-success">I lëshuar</span><Link to={`/portal/reports/${entry.entry.id}`}>Hap raportin</Link></>}</div></article></div>
  })}</div>{hasMore && <button type="button" className="btn btn-secondary" onClick={onMore}>Shfaq më shumë</button>}</section>
}
