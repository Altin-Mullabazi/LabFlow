import { formatDateTime } from '../api'
import type { HistoryEntry } from './groupResults'

const width = 560
const height = 180
const pad = { top: 16, right: 16, bottom: 28, left: 48 }

const label = (value: number) => String(Number(value.toFixed(3))).replace('.', ',')
const date = (value: string) => formatDateTime(value).slice(0, 10)

/**
 * A line chart of the numeric values of one analysis, oldest to newest, with the normal range of the latest result as
 * a band when it reads as "low-high". The accessible name lists every value; a visually hidden table repeats them.
 */
export function HistoryChart({ name, entries }: { name: string; entries: HistoryEntry[] }) {
  const values = entries.map((e) => e.number!)
  const range = entries[entries.length - 1].range
  const low = Math.min(...values, ...(range ? [range[0]] : []))
  const high = Math.max(...values, ...(range ? [range[1]] : []))
  const spread = high - low || Math.abs(high) || 1
  const min = low - spread * 0.1
  const max = high + spread * 0.1
  const innerW = width - pad.left - pad.right
  const innerH = height - pad.top - pad.bottom
  const x = (i: number) => pad.left + (entries.length === 1 ? innerW / 2 : (i * innerW) / (entries.length - 1))
  const y = (v: number) => pad.top + innerH - ((v - min) / (max - min)) * innerH
  const points = entries.map((e, i) => `${x(i)},${y(e.number!)}`).join(' ')
  const unit = entries[entries.length - 1].unit
  const description = `${name}: ${entries.map((e) => `${e.value}${e.unit ? ` ${e.unit}` : ''} më ${date(e.issuedAt)}`).join(', ')}${
    range ? `. Intervali normal ${label(range[0])}–${label(range[1])}` : ''
  }`

  return (
    <figure className="history-chart">
      <svg viewBox={`0 0 ${width} ${height}`} role="img" aria-label={description} preserveAspectRatio="xMidYMid meet">
        {range && (
          <rect
            className="history-band"
            x={pad.left}
            width={innerW}
            y={y(range[1])}
            height={Math.max(1, y(range[0]) - y(range[1]))}
          />
        )}
        <line className="history-axis" x1={pad.left} x2={pad.left} y1={pad.top} y2={pad.top + innerH} />
        <line className="history-axis" x1={pad.left} x2={pad.left + innerW} y1={pad.top + innerH} y2={pad.top + innerH} />
        <text className="history-tick" x={pad.left - 6} y={y(high) + 4} textAnchor="end">
          {label(high)}
        </text>
        <text className="history-tick" x={pad.left - 6} y={y(low) + 4} textAnchor="end">
          {label(low)}
        </text>
        <polyline className="history-line" points={points} fill="none" />
        {entries.map((e, i) => (
          <circle key={`${e.reportId}-${i}`} className="history-point" cx={x(i)} cy={y(e.number!)} r={4} />
        ))}
        <text className="history-tick" x={x(0)} y={height - 8} textAnchor={entries.length === 1 ? 'middle' : 'start'}>
          {date(entries[0].issuedAt)}
        </text>
        {entries.length > 1 && (
          <text className="history-tick" x={x(entries.length - 1)} y={height - 8} textAnchor="end">
            {date(entries[entries.length - 1].issuedAt)}
          </text>
        )}
      </svg>
      <figcaption className="history-legend muted">
        {unit && <span>Njësia: {unit}</span>}
        {range && <span><span className="history-legend-band" aria-hidden="true" /> Intervali normal</span>}
      </figcaption>
      <table className="visually-hidden">
        <caption>{name}: vlerat sipas datës</caption>
        <thead>
          <tr>
            <th scope="col">Data</th>
            <th scope="col">Vlera</th>
          </tr>
        </thead>
        <tbody>
          {entries.map((e, i) => (
            <tr key={`${e.reportId}-${i}`}>
              <td>{date(e.issuedAt)}</td>
              <td>
                {e.value}
                {e.unit ? ` ${e.unit}` : ''}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </figure>
  )
}
