import { useState, type FormEvent } from 'react'
import { Navigate, useLocation, useNavigate } from 'react-router'
import { Alert } from '../../../shared/feedback'
import { LogoMark } from '../../../shared/icons'
import { usePageTitle } from '../../../shared/usePageTitle'
import { signIn, signInErrorMessage } from '../api'
import { getProfile } from '../session'
import '../staff.css'

/** Staff login: email and password, then the profile is loaded and the staff pages open. */
export function StaffLoginPage() {
  usePageTitle('Hyrje për stafin')
  const navigate = useNavigate()
  const location = useLocation()
  const expired = (location.state as { expired?: boolean } | null)?.expired === true

  const [email, setEmail] = useState('')
  // Kept only until the form is sent; never stored or logged.
  const [password, setPassword] = useState('')
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<string | null>(null)

  if (getProfile() !== null) return <Navigate to="/staff" replace />

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    const trimmed = email.trim()
    if (!trimmed || !password) return
    const sent = password
    setPassword('')
    setPending(true)
    setError(null)
    try {
      await signIn(trimmed, sent)
      navigate('/staff', { replace: true })
    } catch (e) {
      setError(signInErrorMessage(e))
      setPending(false)
    }
  }

  return (
    <section className="staff-login" aria-labelledby="staff-login-title">
      <div className="card staff-login-card">
        <div className="staff-login-head">
          <LogoMark className="staff-login-logo" />
          <p className="staff-kicker">Stafi i laboratorit</p>
          <h1 id="staff-login-title" className="staff-login-title">
            Hyrje për stafin
          </h1>
        </div>

        {expired && !error && <Alert kind="info">Sesioni skadoi. Hyni përsëri.</Alert>}

        <form className="stack" onSubmit={onSubmit}>
          <div className="field">
            <label htmlFor="staff-email">Email</label>
            <input
              id="staff-email"
              name="email"
              className="input"
              type="email"
              autoComplete="username"
              required
              value={email}
              onChange={(e) => setEmail(e.target.value)}
            />
          </div>
          <div className="field">
            <label htmlFor="staff-password">Fjalëkalimi</label>
            <input
              id="staff-password"
              name="password"
              className="input"
              type="password"
              autoComplete="current-password"
              aria-invalid={error ? true : undefined}
              required
              value={password}
              onChange={(e) => setPassword(e.target.value)}
            />
          </div>
          <button type="submit" className="btn btn-primary btn-block btn-lg" disabled={pending}>
            {pending ? 'Duke hyrë…' : 'Hyr'}
          </button>
        </form>

        {pending && (
          <p role="status" className="visually-hidden">
            Duke hyrë…
          </p>
        )}
        {error && <Alert kind="error">{error}</Alert>}
      </div>
    </section>
  )
}
