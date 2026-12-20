import { priorityLabel } from '../samples/statusLabels'

/** The priority as text in a badge; urgent work is also bold and strong-coloured, never colour alone. */
export function PriorityBadge({ priority }: { priority: string }) {
  const urgent = priority === 'Urgent'
  return (
    <span className={urgent ? 'badge badge-danger priority-urgent' : 'badge badge-neutral'}>{priorityLabel(priority)}</span>
  )
}
