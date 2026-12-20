import { useState, type FormEvent } from 'react'
import { Link } from 'react-router'
import { Alert } from '../../../shared/feedback'
import { usePageTitle } from '../../../shared/usePageTitle'
import { changePassword } from '../api'
import { passwordChangeError } from '../passwordErrors'
import { useStaffErrorHandler } from '../samples/errors'

/** The signed-in staff member changes their own password; the fields are cleared after every attempt. */
export function AccountPage() {
  usePageTitle('Ndrysho fjalëkalimin')
  const handleError = useStaffErrorHandler()
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [repeat, setRepeat] = useState('')
  const [pending, setPending] = useState(false)
  const [done, setDone] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [rules, setRules] = useState<string[]>([])

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    setDone(false)
    setError(null)
    setRules([])
    if (!current || !next) {
      setError('Plotësoni fjalëkalimin aktual dhe të riun.')
      return
    }
    if (next !== repeat) {
      setError('Fjalëkalimet e reja nuk përputhen.')
      setNext('')
      setRepeat('')
      return
    }
    const sent = { current, next }
    setCurrent('')
    setNext('')
    setRepeat('')
    setPending(true)
    try {
      await changePassword(sent.current, sent.next)
      setDone(true)
    } catch (e) {
      const refused = passwordChangeError(e)
      if (refused) {
        setError(refused.message)
        setRules(refused.rules)
      } else {
        const message = handleError(e)
        if (message !== null) setError(message)
      }
    } finally {
      setPending(false)
    }
  }

  return (
    <section className="stack stack-lg">
      <header className="page-header">
        <Link to="/staff">← Ballina</Link>
        <h1 className="page-title">Ndrysho fjalëkalimin</h1>
      </header>
      <form className="card stack" onSubmit={onSubmit} noValidate>
        <div className="field">
          <label htmlFor="current-password">Fjalëkalimi aktual</label>
          <input
            id="current-password"
            className="input"
            type="password"
            autoComplete="current-password"
            value={current}
            onChange={(e) => setCurrent(e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor="new-password">Fjalëkalimi i ri</label>
          <input
            id="new-password"
            className="input"
            type="password"
            autoComplete="new-password"
            aria-describedby="new-password-hint"
            value={next}
            onChange={(e) => setNext(e.target.value)}
          />
          <p id="new-password-hint" className="field-hint">
            Të paktën 10 karaktere, me shkronja të mëdha e të vogla, shifra dhe një simbol.
          </p>
        </div>
        <div className="field">
          <label htmlFor="repeat-password">Përsërit fjalëkalimin e ri</label>
          <input
            id="repeat-password"
            className="input"
            type="password"
            autoComplete="new-password"
            value={repeat}
            onChange={(e) => setRepeat(e.target.value)}
          />
        </div>
        <div>
          <button type="submit" className="btn btn-primary" disabled={pending}>
            {pending ? 'Duke ndryshuar…' : 'Ndrysho fjalëkalimin'}
          </button>
        </div>
        {done && <Alert kind="success">Fjalëkalimi u ndryshua.</Alert>}
        {error && (
          <div className="alert alert-error">
            <div role="alert">
              <p>{error}</p>
              {rules.length > 0 && (
                <ul>
                  {rules.map((rule) => (
                    <li key={rule}>{rule}</li>
                  ))}
                </ul>
              )}
            </div>
          </div>
        )}
      </form>
    </section>
  )
}
