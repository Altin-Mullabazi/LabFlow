export function StatTile({ label, value, note }: { label: string; value: number | string; note: string }) {
  return <article className="stat-tile"><p className="section-caption">{label}</p><strong>{value}</strong><p>{note}</p></article>
}
