import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { ApiError } from '../../../../shared/api/client'
import { Alert } from '../../../../shared/feedback'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { getRole } from '../../session'
import { findSampleByBarcode } from '../api'
import { useStaffErrorHandler } from '../errors'
import { can, sampleRoles } from '../roles'
import '../samples.css'

/** Samples: find one by barcode (a scanner types it and sends Enter) and register a new one. */
export function SamplesPage() {
  usePageTitle('Mostrat')
  const navigate = useNavigate()
  const handleError = useStaffErrorHandler()
  const [barcode, setBarcode] = useState('')
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    const value = barcode.trim()
    if (!value) return
    setPending(true)
    setError(null)
    try {
      const sample = await findSampleByBarcode(value)
      navigate(`/staff/samples/${sample.sampleId}`)
    } catch (e) {
      setError(e instanceof ApiError && e.status === 404 ? 'Nuk u gjet mostër me këtë barkod.' : handleError(e))
      setPending(false)
    }
  }

  return (
    <section className="stack stack-lg">
      <header className="page-header cluster cluster-between">
        <h1 className="page-title">Mostrat</h1>
        {can(getRole(), sampleRoles.register) && (
          <Link to="/staff/samples/new" className="btn btn-primary">
            Regjistro mostër
          </Link>
        )}
      </header>

      <div className="card stack">
        <form className="stack" onSubmit={onSubmit} role="search" aria-label="Kërkimi i mostrës">
          <div className="field">
            <label htmlFor="barcode-search">Barkodi</label>
            <div className="sample-search">
              <input
                id="barcode-search"
                name="barcode"
                className="input input-code"
                type="text"
                autoComplete="off"
                aria-describedby="barcode-hint"
                required
                value={barcode}
                onChange={(e) => setBarcode(e.target.value)}
              />
              <button type="submit" className="btn btn-primary" disabled={pending}>
                Gjej
              </button>
            </div>
            <p id="barcode-hint" className="field-hint">
              Skanoni barkodin ose shkruajeni dhe shtypni Enter: skaneri e shkruan barkodin në fushë dhe dërgon Enter
              vetë.
            </p>
          </div>
        </form>
        {pending && (
          <p role="status" className="visually-hidden">
            Duke kërkuar…
          </p>
        )}
        {error && <Alert kind="error">{error}</Alert>}
      </div>
    </section>
  )
}
