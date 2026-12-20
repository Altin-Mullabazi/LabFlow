import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { processStatus } from '../samples/statusLabels'
import { PriorityBadge } from './PriorityBadge'
import type { WorklistItem } from './types'

/** A worklist in the server's order; actions only when `actions` is given (the technician's own list). */
export function WorklistTable({
  items,
  actions,
}: {
  items: WorklistItem[]
  actions?: (item: WorklistItem) => ReactNode
}) {
  return (
    <div className="table-wrap table-cards-wrap">
      <table className="table table-cards">
        <thead>
          <tr>
            <th scope="col">Analiza</th>
            <th scope="col">Mostra</th>
            <th scope="col">Prioriteti</th>
            <th scope="col">Statusi</th>
            {actions && (
              <th scope="col" className="actions">
                <span className="visually-hidden">Veprime</span>
              </th>
            )}
          </tr>
        </thead>
        <tbody>
          {items.map((item) => {
            const status = processStatus(item.status)
            return (
              <tr key={item.processId} className={item.priority === 'Urgent' ? 'worklist-urgent' : undefined}>
                <td data-label="Analiza">
                  {item.analysisTypeName} <span className="sample-code">{item.analysisTypeCode}</span>
                </td>
                <td data-label="Mostra">
                  <Link to={`/staff/samples/${item.sampleId}`}>Mostra {item.sampleId}</Link>
                </td>
                <td data-label="Prioriteti">
                  <PriorityBadge priority={item.priority} />
                </td>
                <td data-label="Statusi">
                  <span className={`badge ${status.badge}`}>{status.label}</span>
                </td>
                {actions && <td className="actions">{actions(item)}</td>}
              </tr>
            )
          })}
        </tbody>
      </table>
    </div>
  )
}
