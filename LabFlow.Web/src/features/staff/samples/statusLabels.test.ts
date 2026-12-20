import { describe, expect, it } from 'vitest'
import { priorityLabel, processStatus, requestedAnalysisStatusLabel, resultStatus, sampleStatus } from './statusLabels'

describe('sample status labels', () => {
  it('names every sample status in Albanian', () => {
    expect(['Collected', 'Received', 'Processing', 'Completed', 'Cancelled'].map((s) => sampleStatus(s).label)).toEqual([
      'E mbledhur',
      'E pranuar',
      'Në procesim',
      'E përfunduar',
      'E anuluar',
    ])
  })

  it('names every process and result status in Albanian', () => {
    expect(['Assigned', 'Processing', 'Completed', 'Cancelled'].map((s) => processStatus(s).label)).toEqual([
      'I caktuar',
      'Në procesim',
      'I përfunduar',
      'I anuluar',
    ])
    expect(['Entered', 'Validated', 'Rejected'].map((s) => resultStatus(s).label)).toEqual([
      'I regjistruar',
      'I validuar',
      'I refuzuar',
    ])
  })

  it('shows an unknown status as it is, with a neutral badge', () => {
    expect(sampleStatus('Lost')).toEqual({ label: 'Lost', badge: 'badge-neutral' })
    expect(processStatus('Paused').label).toBe('Paused')
    expect(resultStatus('Draft').label).toBe('Draft')
    expect(requestedAnalysisStatusLabel('Odd')).toBe('Odd')
    expect(priorityLabel('Stat')).toBe('Stat')
  })

  it('gives each known status its own badge class', () => {
    expect(sampleStatus('Completed').badge).toBe('badge-success')
    expect(sampleStatus('Cancelled').badge).toBe('badge-danger')
    expect(requestedAnalysisStatusLabel('SampleReceived')).toBe('Mostra e pranuar')
    expect(priorityLabel('Urgent')).toBe('Urgjente')
  })
})
