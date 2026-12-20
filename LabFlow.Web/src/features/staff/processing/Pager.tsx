/** "Para" / "Pas" paging of a list without a total count. */
export function Pager({
  page,
  hasNext,
  disabled,
  onPage,
}: {
  page: number
  hasNext: boolean
  disabled?: boolean
  onPage: (page: number) => void
}) {
  if (page === 1 && !hasNext) return null
  return (
    <nav className="cluster cluster-between" aria-label="Faqet">
      <button type="button" className="btn btn-secondary btn-sm" disabled={disabled || page === 1} onClick={() => onPage(page - 1)}>
        Para
      </button>
      <span aria-live="polite">Faqja {page}</span>
      <button type="button" className="btn btn-secondary btn-sm" disabled={disabled || !hasNext} onClick={() => onPage(page + 1)}>
        Pas
      </button>
    </nav>
  )
}
