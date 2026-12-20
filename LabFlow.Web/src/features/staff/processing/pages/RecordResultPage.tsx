import { useState, type FormEvent } from 'react'
import { Link, useLocation, useNavigate, useParams } from 'react-router'
import { Alert } from '../../../../shared/feedback'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { useStaffErrorHandler } from '../../samples/errors'
import { recordResult } from '../api'
import { resultLimits } from '../limits'
import type { ResultLocationState, WorklistLocationState } from '../types'
import '../processing.css'

const optional = (value: string) => (value.trim() === '' ? null : value.trim())

/** Enters the result of a running process; once validated it cannot change, so saving asks for confirmation. */
export function RecordResultPage() {
  usePageTitle('Regjistro rezultatin')
  const processId = Number(useParams().id)
  const navigate = useNavigate()
  const location = useLocation()
  const analysis = (location.state as ResultLocationState | null) ?? {}
  const handleError = useStaffErrorHandler()

  const [value, setValue] = useState('')
  const [unit, setUnit] = useState('')
  const [normalRange, setNormalRange] = useState('')
  const [interpretation, setInterpretation] = useState('')
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    const trimmedValue = value.trim()
    if (!trimmedValue) {
      setError('Vlera e rezultatit është e detyrueshme.')
      return
    }
    const summary = optional(unit) ? `${trimmedValue} ${optional(unit)}` : trimmedValue
    if (!window.confirm(`Ta ruaj rezultatin ${summary}? Pas validimit rezultati nuk mund të ndryshohet.`)) return

    setPending(true)
    try {
      await recordResult(processId, {
        value: trimmedValue,
        unit: optional(unit),
        normalRange: optional(normalRange),
        interpretation: optional(interpretation),
      })
      const state: WorklistLocationState = { notice: 'Rezultati u regjistrua. Pret validim nga një teknik tjetër.' }
      navigate('/staff/worklist', { replace: true, state })
    } catch (e) {
      const message = handleError(e)
      if (message !== null) setError(message)
      setPending(false)
    }
  }

  const title = analysis.analysisTypeName
    ? `${analysis.analysisTypeName} (${analysis.analysisTypeCode})`
    : `Procesi ${processId}`

  return (
    <section className="stack stack-lg">
      <header className="page-header">
        <Link to="/staff/worklist">← Lista ime e punës</Link>
        <h1 className="page-title">Regjistro rezultatin</h1>
        <p className="page-subtitle">
          {title}
          {analysis.sampleId !== undefined && ` · Mostra ${analysis.sampleId}`}
        </p>
      </header>

      <form className="card stack" onSubmit={onSubmit} noValidate>
        <div className="field">
          <label htmlFor="result-value">Vlera</label>
          <input
            id="result-value"
            className="input"
            type="text"
            required
            maxLength={resultLimits.value}
            autoComplete="off"
            value={value}
            onChange={(e) => setValue(e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor="result-unit">Njësia</label>
          <input
            id="result-unit"
            className="input"
            type="text"
            maxLength={resultLimits.unit}
            autoComplete="off"
            value={unit}
            onChange={(e) => setUnit(e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor="result-normal-range">Intervali normal</label>
          <input
            id="result-normal-range"
            className="input"
            type="text"
            maxLength={resultLimits.normalRange}
            autoComplete="off"
            value={normalRange}
            onChange={(e) => setNormalRange(e.target.value)}
          />
        </div>
        <div className="field">
          <label htmlFor="result-interpretation">Interpretimi</label>
          <textarea
            id="result-interpretation"
            className="input"
            rows={4}
            maxLength={resultLimits.interpretation}
            aria-describedby="result-interpretation-count"
            value={interpretation}
            onChange={(e) => setInterpretation(e.target.value)}
          />
          <p id="result-interpretation-count" className="field-count">
            {interpretation.length}/{resultLimits.interpretation}
          </p>
        </div>
        <div>
          <button type="submit" className="btn btn-primary" disabled={pending}>
            {pending ? 'Duke ruajtur…' : 'Ruaj rezultatin'}
          </button>
        </div>
        {error && <Alert kind="error">{error}</Alert>}
      </form>
    </section>
  )
}
