import { useCallback, useState } from 'react'
import { Alert, EmptyState, LoadingRows } from '../../../../shared/feedback'
import { RefreshIcon } from '../../../../shared/icons'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { useStaffErrorHandler } from '../../samples/errors'
import { getPendingValidation, rejectResult, validateResult } from '../api'
import { Pager } from '../Pager'
import { reviewErrorMessage } from '../reviewErrors'
import type { PendingResultItem } from '../types'
import { usePagedList } from '../useList'
import '../../samples/samples.css'
import '../processing.css'

const withUnit = (item: PendingResultItem) => (item.unit ? `${item.value} ${item.unit}` : item.value)

/** Results entered by other technicians, waiting for validation: validate or reject each one. */
export function ValidationPage() {
  usePageTitle('Validimi i rezultateve')
  const handleError = useStaffErrorHandler()
  const load = useCallback((page: number, signal: AbortSignal) => getPendingValidation(page, signal), [])
  const { page, setPage, state, reload } = usePagedList<PendingResultItem>(load)
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  async function review(item: PendingResultItem, kind: 'validate' | 'reject') {
    const question =
      kind === 'validate'
        ? `Ta validoj rezultatin ${withUnit(item)} të analizës ${item.analysisTypeCode}? Pas validimit rezultati nuk ndryshohet.`
        : `Ta refuzoj rezultatin ${withUnit(item)} të analizës ${item.analysisTypeCode}? Procesi mbyllet dhe analiza do të duhet t'i caktohet përsëri një tekniku.`
    if (!window.confirm(question)) return
    setBusy(true)
    setError(null)
    setNotice(null)
    try {
      await (kind === 'validate' ? validateResult(item.resultId) : rejectResult(item.resultId))
      setNotice(kind === 'validate' ? 'Rezultati u validua.' : 'Rezultati u refuzua. Analiza duhet të caktohet përsëri.')
      reload()
    } catch (e) {
      const message = reviewErrorMessage(e, handleError)
      if (message !== null) setError(message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="stack stack-lg">
      <header className="page-header cluster cluster-between">
        <h1 className="page-title">Validimi i rezultateve</h1>
        <button type="button" className="btn btn-secondary btn-sm" onClick={reload}>
          <RefreshIcon />
          Rifresko
        </button>
      </header>
      <p className="muted">Këtu shfaqen rezultatet e regjistruara nga teknikë të tjerë; rezultatet tuaja i validon dikush tjetër.</p>

      {notice && <Alert kind="success">{notice}</Alert>}
      {error && <Alert kind="error">{error}</Alert>}

      {state.kind === 'loading' && <LoadingRows label="Duke ngarkuar rezultatet…" />}
      {state.kind === 'error' && <Alert kind="error">{state.message}</Alert>}
      {state.kind === 'ready' && state.items.length === 0 && <EmptyState title="Nuk ka rezultate që presin validim." />}
      {state.kind === 'ready' && state.items.length > 0 && (
        <div className="table-wrap table-cards-wrap">
          <table className="table table-cards">
            <thead>
              <tr>
                <th scope="col">Analiza</th>
                <th scope="col">Vlera</th>
                <th scope="col">Intervali normal</th>
                <th scope="col">Interpretimi</th>
                <th scope="col" className="actions">
                  <span className="visually-hidden">Veprime</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {state.items.map((item) => (
                <tr key={item.resultId}>
                  <td data-label="Analiza">
                    {item.analysisTypeName} <span className="sample-code">{item.analysisTypeCode}</span>
                  </td>
                  <td data-label="Vlera" className="result-value">
                    {withUnit(item)}
                  </td>
                  <td data-label="Intervali normal">{item.normalRange ?? '—'}</td>
                  <td data-label="Interpretimi">{item.interpretation ?? '—'}</td>
                  <td className="actions">
                    <div className="cluster">
                      <button
                        type="button"
                        className="btn btn-primary btn-sm"
                        disabled={busy}
                        onClick={() => void review(item, 'validate')}
                      >
                        Valido
                      </button>
                      <button
                        type="button"
                        className="btn btn-danger btn-sm"
                        disabled={busy}
                        onClick={() => void review(item, 'reject')}
                      >
                        Refuzo
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {/* The server leaves out cancelled analyses after paging, so a short page may still have a next one. */}
      {state.kind === 'ready' && <Pager page={page} hasNext={state.items.length > 0} onPage={setPage} />}
    </section>
  )
}
