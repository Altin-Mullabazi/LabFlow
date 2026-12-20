import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Navigate, useLocation, useNavigate } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { Alert } from '../../../shared/feedback'
import { LogoMark } from '../../../shared/icons'
import { usePageTitle } from '../../../shared/usePageTitle'
import { requestOtp, verifyOtp } from '../api'
import { isLoggedIn, saveSession } from '../session'
import '../portal.css'

const resendSeconds = 60
/** OtpOptions.CodeLength of the API. */
const codeLength = 6
const sentMessage = 'Nëse numri është i regjistruar dhe telefoni i verifikuar, do të merrni një kod me SMS.'

function errorMessage(error: unknown): string {
  if (error instanceof ApiError && error.status === 403) return 'Kodi nuk është i vlefshëm ose ka skaduar.'
  if (error instanceof ApiError && error.status === 429) return 'Shumë kërkesa. Provoni pas një minute.'
  return 'Gabim në lidhje me serverin. Provoni përsëri.'
}

/** Patient portal login: personal number, then the SMS code. */
export function PortalPage() {
  usePageTitle('Hyrje në portal')
  const navigate = useNavigate()
  const location = useLocation()
  const expired = (location.state as { expired?: boolean } | null)?.expired === true

  const [step, setStep] = useState<1 | 2>(1)
  const [personalNumber, setPersonalNumber] = useState('')
  const [code, setCode] = useState('')
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [info, setInfo] = useState<string | null>(null)
  const [resendUntil, setResendUntil] = useState(0)
  const [secondsLeft, setSecondsLeft] = useState(0)
  const codeInput = useRef<HTMLInputElement>(null)

  useEffect(() => {
    const tick = () => setSecondsLeft(Math.max(0, Math.ceil((resendUntil - Date.now()) / 1000)))
    tick()
    if (resendUntil <= Date.now()) return
    const timer = window.setInterval(tick, 250)
    return () => window.clearInterval(timer)
  }, [resendUntil])

  useEffect(() => {
    if (step === 2) codeInput.current?.focus()
  }, [step])

  if (isLoggedIn()) return <Navigate to="/portal/reports" replace />

  async function sendCode() {
    const number = personalNumber.trim()
    if (!number) return
    setPending(true)
    setError(null)
    setInfo(null)
    try {
      await requestOtp(number)
      setPersonalNumber(number)
      setInfo(sentMessage)
      setCode('')
      setResendUntil(Date.now() + resendSeconds * 1000)
      setStep(2)
    } catch (e) {
      setError(errorMessage(e))
    } finally {
      setPending(false)
    }
  }

  function onSendSubmit(event: FormEvent) {
    event.preventDefault()
    void sendCode()
  }

  async function onVerifySubmit(event: FormEvent) {
    event.preventDefault()
    const trimmed = code.trim()
    if (!trimmed) return
    setPending(true)
    setError(null)
    try {
      const auth = await verifyOtp(personalNumber, trimmed)
      saveSession(auth.accessToken, auth.expiresAtUtc)
      navigate('/portal/reports', { replace: true })
    } catch (e) {
      setError(errorMessage(e))
      setPending(false)
    }
  }

  function changeNumber() {
    setStep(1)
    setCode('')
    setError(null)
    setInfo(null)
    setResendUntil(0)
  }

  return (
    <section className="login" aria-labelledby="login-title">
      <div className="card login-card">
        <div className="login-head">
          <LogoMark className="login-logo" />
          <p className="login-kicker">Portali i pacientit</p>
          <h1 id="login-title" className="login-title">
            Hyrje në portal
          </h1>
        </div>

        <ol className="login-steps" aria-label="Hapat e hyrjes">
          <li className={step === 1 ? 'active' : 'done'} aria-current={step === 1 ? 'step' : undefined}>
            <span className="login-step-number" aria-hidden="true">
              1
            </span>
            Numri personal
          </li>
          <li className={step === 2 ? 'active' : ''} aria-current={step === 2 ? 'step' : undefined}>
            <span className="login-step-number" aria-hidden="true">
              2
            </span>
            Kodi me SMS
          </li>
        </ol>

        {expired && step === 1 && !info && <Alert kind="info">Sesioni ka skaduar. Hyni përsëri.</Alert>}

        {step === 1 ? (
          <form className="stack" onSubmit={onSendSubmit}>
            <div className="field">
              <label htmlFor="personal-number">Numri personal</label>
              <input
                id="personal-number"
                name="personalNumber"
                className="input"
                type="text"
                inputMode="numeric"
                autoComplete="off"
                aria-describedby="personal-number-hint"
                required
                value={personalNumber}
                onChange={(e) => setPersonalNumber(e.target.value)}
              />
              <p id="personal-number-hint" className="field-hint">
                Do të dërgojmë një kod njëpërdorimsh në telefonin e verifikuar.
              </p>
            </div>
            <button type="submit" className="btn btn-primary btn-block btn-lg" disabled={pending}>
              {pending ? 'Duke dërguar…' : 'Dërgo kodin'}
            </button>
          </form>
        ) : (
          <form className="stack" onSubmit={onVerifySubmit}>
            {info && <Alert kind="info">{info}</Alert>}
            <div className="field">
              <label htmlFor="otp-code">Kodi nga SMS</label>
              <input
                id="otp-code"
                name="code"
                ref={codeInput}
                className="input input-code"
                type="text"
                inputMode="numeric"
                autoComplete="one-time-code"
                maxLength={codeLength}
                aria-invalid={error ? true : undefined}
                required
                value={code}
                onChange={(e) => setCode(e.target.value)}
              />
            </div>
            <button type="submit" className="btn btn-primary btn-block btn-lg" disabled={pending}>
              Hyr
            </button>
            <div className="cluster cluster-between">
              <button type="button" className="link-button" onClick={changeNumber} disabled={pending}>
                Ndrysho numrin
              </button>
              <button
                type="button"
                className="btn btn-ghost btn-sm"
                onClick={() => void sendCode()}
                disabled={pending || secondsLeft > 0}
              >
                Dërgo përsëri kodin{secondsLeft > 0 ? ` (${secondsLeft} s)` : ''}
              </button>
            </div>
          </form>
        )}

        {error && <Alert kind="error">{error}</Alert>}
      </div>
    </section>
  )
}
