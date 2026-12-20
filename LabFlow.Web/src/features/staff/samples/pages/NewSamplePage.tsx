import { useEffect, useState, type FormEvent } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router'
import { ApiError } from '../../../../shared/api/client'
import { Alert } from '../../../../shared/feedback'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { findPatient, listAnalysisTypes, registerSample } from '../api'
import { useStaffErrorHandler } from '../errors'
import { localInputToUtcIso, toLocalInput } from '../format'
import type { SampleLocationState } from '../types'
import '../samples.css'

interface ChosenPatient {
  patientId: number
  name: string | null
}

function patientFromQuery(value: string | null): ChosenPatient | null {
  const id = Number(value)
  return value !== null && Number.isInteger(id) && id > 0 ? { patientId: id, name: null } : null
}

/** Registers a collected sample: patient (by personal number or ?patientId=), sample type and collection time. */
export function NewSamplePage() {
  usePageTitle('Regjistro mostër')
  const navigate = useNavigate()
  const handleError = useStaffErrorHandler()
  const [searchParams] = useSearchParams()

  const [patient, setPatient] = useState<ChosenPatient | null>(() => patientFromQuery(searchParams.get('patientId')))
  const [personalNumber, setPersonalNumber] = useState('')
  const [searching, setSearching] = useState(false)
  const [patientError, setPatientError] = useState<string | null>(null)
  const [sampleType, setSampleType] = useState('')
  const [sampleTypes, setSampleTypes] = useState<string[]>([])
  const [collected, setCollected] = useState(() => toLocalInput(new Date()))
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [maxCollected] = useState(() => toLocalInput(new Date()))

  useEffect(() => {
    const controller = new AbortController()
    listAnalysisTypes(controller.signal)
      .then((types) => {
        const unique = [...new Set(types.map((t) => t.requiredSampleType.trim()).filter(Boolean))]
        setSampleTypes(unique.sort((a, b) => a.localeCompare(b, 'sq')))
      })
      .catch(() => {
        // Suggestions only: free text still works.
      })
    return () => controller.abort()
  }, [])

  async function searchPatient() {
    const number = personalNumber.trim()
    if (!number) return
    setSearching(true)
    setPatientError(null)
    try {
      const found = await findPatient(number)
      setPatient({ patientId: found.patientId, name: `${found.firstName} ${found.lastName}` })
    } catch (e) {
      setPatient(null)
      setPatientError(e instanceof ApiError && e.status === 404 ? 'Nuk u gjet pacient me këtë numër personal.' : handleError(e))
    } finally {
      setSearching(false)
    }
  }

  async function onSubmit(event: FormEvent) {
    event.preventDefault()
    setError(null)
    if (!patient) {
      setError('Zgjidhni pacientin para regjistrimit.')
      return
    }
    const type = sampleType.trim()
    if (!type) {
      setError('Shkruani llojin e mostrës.')
      return
    }
    const collectionDate = localInputToUtcIso(collected)
    if (!collectionDate) {
      setError('Data e mbledhjes nuk është e vlefshme.')
      return
    }
    if (Date.parse(collectionDate) > Date.now()) {
      setError('Data e mbledhjes nuk mund të jetë në të ardhmen.')
      return
    }

    setPending(true)
    try {
      const { sampleId } = await registerSample(patient.patientId, type, collectionDate)
      const state: SampleLocationState = { registered: true, patientName: patient.name ?? undefined }
      navigate(`/staff/samples/${sampleId}`, { replace: true, state })
    } catch (e) {
      setError(handleError(e))
      setPending(false)
    }
  }

  return (
    <section className="stack stack-lg">
      <header className="page-header">
        <Link to="/staff/samples">← Mostrat</Link>
        <h1 className="page-title">Regjistro mostër</h1>
      </header>

      <div className="card stack">
        <div className="field">
          <label htmlFor="patient-personal-number">Numri personal i pacientit</label>
          <div className="sample-search">
            <input
              id="patient-personal-number"
              name="personalNumber"
              className="input"
              type="text"
              inputMode="numeric"
              autoComplete="off"
              value={personalNumber}
              onChange={(e) => setPersonalNumber(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') {
                  e.preventDefault()
                  void searchPatient()
                }
              }}
            />
            <button type="button" className="btn btn-secondary" onClick={() => void searchPatient()} disabled={searching}>
              Kërko
            </button>
          </div>
        </div>
        {searching && (
          <p role="status" className="visually-hidden">
            Duke kërkuar pacientin…
          </p>
        )}
        {patientError && <Alert kind="error">{patientError}</Alert>}
        {patient && (
          <p className="sample-patient" role="status" data-testid="chosen-patient">
            Pacienti: {patient.name ? `${patient.name} (ID ${patient.patientId})` : `ID ${patient.patientId}`}
          </p>
        )}

        <form className="stack" onSubmit={onSubmit} noValidate>
          <div className="field">
            <label htmlFor="sample-type">Lloji i mostrës</label>
            <input
              id="sample-type"
              name="sampleType"
              className="input"
              type="text"
              list="sample-type-options"
              autoComplete="off"
              required
              value={sampleType}
              onChange={(e) => setSampleType(e.target.value)}
            />
            <datalist id="sample-type-options">
              {sampleTypes.map((type) => (
                <option key={type} value={type} />
              ))}
            </datalist>
          </div>
          <div className="field">
            <label htmlFor="collection-date">Data dhe ora e mbledhjes</label>
            <input
              id="collection-date"
              name="collectionDate"
              className="input"
              type="datetime-local"
              required
              max={maxCollected}
              value={collected}
              onChange={(e) => setCollected(e.target.value)}
            />
          </div>
          <button type="submit" className="btn btn-primary" disabled={pending}>
            {pending ? 'Duke regjistruar…' : 'Regjistro'}
          </button>
        </form>
        {error && <Alert kind="error">{error}</Alert>}
      </div>
    </section>
  )
}
