import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { ApiError } from '../../../../shared/api/client'
import { Alert, LoadingRows } from '../../../../shared/feedback'
import { PrintIcon } from '../../../../shared/icons'
import { usePageTitle } from '../../../../shared/usePageTitle'
import { getSample } from '../api'
import { isAbort, useStaffErrorHandler } from '../errors'
import { formatDateTime } from '../format'
import type { SampleDetail } from '../types'
import '../samples.css'

/** A small printable label of a sample, outside the site layout: the barcode as large text and the sample data. */
export function SampleLabelPage() {
  usePageTitle('Etiketa e mostrës')
  const id = Number(useParams().id)
  const handleError = useStaffErrorHandler()
  const [sample, setSample] = useState<SampleDetail | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    getSample(id, controller.signal)
      .then(setSample)
      .catch((e: unknown) => {
        if (isAbort(e)) return
        setError(e instanceof ApiError && e.status === 404 ? 'Mostra nuk u gjet.' : handleError(e))
      })
    return () => controller.abort()
  }, [id, handleError])

  return (
    <main className="label-page">
      <div className="label-tools cluster">
        <Link to={`/staff/samples/${id}`}>← Kthehu te mostra</Link>
        {sample && (
          <button type="button" className="btn btn-primary btn-sm" onClick={() => window.print()}>
            <PrintIcon />
            Printo
          </button>
        )}
      </div>
      {error && <Alert kind="error">{error}</Alert>}
      {!sample && !error && <LoadingRows label="Duke ngarkuar etiketën…" count={1} />}
      {sample && (
        <article className="sample-label" aria-label="Etiketa e mostrës">
          <p className="sample-label-barcode">{sample.barcode}</p>
          <dl className="sample-label-facts">
            <div>
              <dt>Pacienti</dt>
              <dd>ID {sample.patientId}</dd>
            </div>
            <div>
              <dt>Lloji</dt>
              <dd>{sample.sampleType}</dd>
            </div>
            <div>
              <dt>Mbledhur</dt>
              <dd>{formatDateTime(sample.collectionDate)}</dd>
            </div>
          </dl>
        </article>
      )}
    </main>
  )
}
