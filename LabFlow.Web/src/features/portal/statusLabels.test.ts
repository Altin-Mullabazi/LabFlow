import { describe, expect, it } from 'vitest'
import { analysisStatusLabel, analysisSteps, requestStatusLabel } from './statusLabels'

describe('statusLabels', () => {
  it.each([
    ['Registered', 'E regjistruar', 'neutral'],
    ['InProgress', 'Në procesim', 'info'],
    ['Completed', 'E përfunduar', 'success'],
    ['Cancelled', 'E anuluar', 'danger'],
  ])('request status %s is "%s" (%s)', (status, label, tone) => {
    expect(requestStatusLabel(status)).toEqual({ label, tone })
  })

  it.each([
    ['Requested', 'E kërkuar', 'neutral'],
    ['SampleReceived', 'Mostra u pranua', 'info'],
    ['InProgress', 'Në procesim', 'info'],
    ['Completed', 'E përfunduar', 'success'],
    ['Cancelled', 'E anuluar', 'danger'],
  ])('analysis status %s is "%s" (%s)', (status, label, tone) => {
    expect(analysisStatusLabel(status)).toEqual({ label, tone })
  })

  it('shows an unknown status as it came, never inherited object keys', () => {
    expect(requestStatusLabel('OnHold')).toEqual({ label: 'OnHold', tone: 'neutral' })
    expect(analysisStatusLabel('toString')).toEqual({ label: 'toString', tone: 'neutral' })
  })

  it('lists the four steps of an analysis in order', () => {
    expect(analysisSteps).toEqual(['Requested', 'SampleReceived', 'InProgress', 'Completed'])
  })
})
