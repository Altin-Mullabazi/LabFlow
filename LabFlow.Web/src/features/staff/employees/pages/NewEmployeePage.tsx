import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { Alert } from '../../../../shared/feedback'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { roleLabel, StaffRoles } from '../../roles'
import { useStaffErrorHandler } from '../../samples/errors'
import { createEmployee } from '../api'
import { employeeErrorMessage } from '../errors'

interface Created {
  employeeId: number
  fullName: string
  /** Kept only in this component's state: gone when the page is left; never stored, logged or put in the URL. */
  temporaryPassword: string
}

/** Creates an employee and shows the generated temporary password once. */
export function NewEmployeePage() {
  usePageTitle('Punonjës i ri')
  const handleError = useStaffErrorHandler()
  const [personalNumber, setPersonalNumber] = useState('')
  const [fullName, setFullName] = useState('')
  const [email, setEmail] = useState('')
  const [role, setRole] = useState<string>(StaffRoles.Technician)
  const [specialization, setSpecialization] = useState('')
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [created, setCreated] = useState<Created | null>(null)
  const [copied, setCopied] = useState<string | null>(null)

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    if (!personalNumber.trim() || !fullName.trim() || !email.trim()) {
      setError('Plotësoni numrin personal, emrin dhe email-in.')
      return
    }
    setPending(true)
    try {
      const result = await createEmployee({
        personalNumber: personalNumber.trim(),
        fullName: fullName.trim(),
        email: email.trim(),
        role,
        specialization: specialization.trim() || null,
      })
      setCreated({ employeeId: result.employeeId, fullName: fullName.trim(), temporaryPassword: result.temporaryPassword })
      setPersonalNumber('')
      setFullName('')
      setEmail('')
      setSpecialization('')
    } catch (e) {
      const message = employeeErrorMessage(e, handleError)
      if (message !== null) setError(message)
    } finally {
      setPending(false)
    }
  }

  async function copy(password: string) {
    try {
      await navigator.clipboard.writeText(password)
      setCopied('Fjalëkalimi u kopjua.')
    } catch {
      setCopied('Kopjimi nuk u lejua: shënojeni fjalëkalimin me dorë.')
    }
  }

  if (created) {
    return (
      <section className="stack stack-lg">
        <header className="page-header">
          <Link to="/staff/employees">← Punonjësit</Link>
          <h1 className="page-title">Punonjësi u krijua</h1>
        </header>
        <div className="card stack" data-testid="temporary-password">
          <p>
            Llogaria e <strong>{created.fullName}</strong> u krijua.
          </p>
          <p>
            Fjalëkalimi i përkohshëm: <span className="code">{created.temporaryPassword}</span>
          </p>
          <div className="cluster">
            <button type="button" className="btn btn-secondary btn-sm" onClick={() => void copy(created.temporaryPassword)}>
              Kopjo
            </button>
            {copied && <p role="status">{copied}</p>}
          </div>
          <Alert kind="info">Shfaqet vetëm një herë. Jepja punonjësit dhe kërkoji ta ndryshojë menjëherë.</Alert>
          <div className="cluster">
            <Link to={`/staff/employees/${created.employeeId}`} className="btn btn-primary">
              Shko te profili
            </Link>
            <button
              type="button"
              className="btn btn-ghost"
              onClick={() => {
                setCreated(null)
                setCopied(null)
              }}
            >
              Krijo një tjetër
            </button>
          </div>
        </div>
      </section>
    )
  }

  return (
    <section className="stack stack-lg">
      <header className="page-header">
        <Link to="/staff/employees">← Punonjësit</Link>
        <h1 className="page-title">Punonjës i ri</h1>
      </header>
      <form className="card stack" onSubmit={onSubmit} noValidate>
        <div className="field">
          <label htmlFor="new-personal-number">Numri personal</label>
          <input
            id="new-personal-number"
            className="input"
            type="text"
            inputMode="numeric"
            autoComplete="off"
            maxLength={20}
            required
            value={personalNumber}
            onChange={(e) => setPersonalNumber(e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor="new-full-name">Emri i plotë</label>
          <input
            id="new-full-name"
            className="input"
            type="text"
            autoComplete="off"
            maxLength={200}
            required
            value={fullName}
            onChange={(e) => setFullName(e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor="new-email">Email</label>
          <input
            id="new-email"
            className="input"
            type="email"
            autoComplete="off"
            maxLength={256}
            required
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor="new-role">Roli</label>
          <select id="new-role" className="input" value={role} onChange={(e) => setRole(e.target.value)}>
            {Object.values(StaffRoles).map((r) => (
              <option key={r} value={r}>
                {roleLabel(r)}
              </option>
            ))}
          </select>
        </div>
        <div className="field">
          <label htmlFor="new-specialization">Specializimi (opsional)</label>
          <input
            id="new-specialization"
            className="input"
            type="text"
            autoComplete="off"
            maxLength={100}
            value={specialization}
            onChange={(e) => setSpecialization(e.target.value)}
          />
        </div>
        <div>
          <button type="submit" className="btn btn-primary" disabled={pending}>
            {pending ? 'Duke krijuar…' : 'Krijo punonjësin'}
          </button>
        </div>
        {error && <Alert kind="error">{error}</Alert>}
      </form>
    </section>
  )
}
