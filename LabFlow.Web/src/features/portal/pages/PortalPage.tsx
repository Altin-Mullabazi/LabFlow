import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Navigate, useLocation, useNavigate } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { requestOtp, verifyOtp } from '../api'
import { isLoggedIn, saveSession } from '../session'
import '../portal.css'

const resendSeconds = 60
const sentMessage = 'Nëse numri është i regjistruar dhe telefoni i verifikuar, do të merrni një kod me SMS.'

function errorMessage(error: unknown): string {
  if (error instanceof ApiError && error.status === 403) return 'Kodi nuk është i vlefshëm ose ka skaduar.'
  if (error instanceof ApiError && error.status === 429) return 'Shumë kërkesa. Provoni pas një minute.'
  return 'Gabim në lidhje me serverin. Provoni përsëri.'
}

/** Patient portal login: personal number, then the SMS code. */
export function PortalPage() {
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
    <section className="portal">
      <h1>Portali i pacientit</h1>
      {expired && step === 1 && !info && (
        <p className="portal-message" role="status">
          Sesioni ka skaduar. Hyni përsëri.
        </p>
      )}

      {step === 1 ? (
        <form className="portal-form" onSubmit={onSendSubmit}>
          <label htmlFor="personal-number">Numri personal</label>
          <input
            id="personal-number"
            name="personalNumber"
            type="text"
            autoComplete="off"
            required
            value={personalNumber}
            onChange={(e) => setPersonalNumber(e.target.value)}
          />
          <button type="submit" disabled={pending}>
            Dërgo kodin
          </button>
        </form>
      ) : (
        <form className="portal-form" onSubmit={onVerifySubmit}>
          {info && (
            <p className="portal-message" role="status">
              {info}
            </p>
          )}
          <label htmlFor="otp-code">Kodi nga SMS</label>
          <input
            id="otp-code"
            name="code"
            ref={codeInput}
            type="text"
            inputMode="numeric"
            autoComplete="one-time-code"
            required
            value={code}
            onChange={(e) => setCode(e.target.value)}
          />
          <button type="submit" disabled={pending}>
            Hyr
          </button>
          <div className="portal-actions">
            <button type="button" className="link-button" onClick={changeNumber} disabled={pending}>
              Ndrysho numrin personal
            </button>
            <button type="button" onClick={() => void sendCode()} disabled={pending || secondsLeft > 0}>
              Dërgo kodin përsëri{secondsLeft > 0 ? ` (${secondsLeft} s)` : ''}
            </button>
          </div>
        </form>
      )}

      {error && (
        <p className="portal-error" role="alert">
          {error}
        </p>
      )}
    </section>
  )
}
