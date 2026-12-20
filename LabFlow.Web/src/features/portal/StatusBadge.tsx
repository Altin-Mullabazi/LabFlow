import type { StatusLabel } from './statusLabels'

/** A status pill: a dot and the label text, so the status never depends on colour alone. */
export function StatusBadge({ status }: { status: StatusLabel }) {
  return <span className={`badge badge-${status.tone}`}>{status.label}</span>
}
