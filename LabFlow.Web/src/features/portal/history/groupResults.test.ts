import { describe, expect, it } from 'vitest'
import type { PortalReportDetail, PortalReportResult } from '../types'
import { filterHistory, formatDifference, groupResults } from './groupResults'

const result = (code: string, value: string, extra: Partial<PortalReportResult> = {}): PortalReportResult => ({
  analysisTypeCode: code,
  analysisTypeName: code === 'GLU' ? 'Glukoza' : code === 'CBC' ? 'Hemogram i plotë' : 'Grupi i gjakut',
  value,
  unit: code === 'GLU' ? 'mmol/L' : null,
  normalRange: code === 'GLU' ? '3.9-6.1' : null,
  interpretation: null,
  ...extra,
})

const report = (reportId: number, issuedAt: string, results: PortalReportResult[]): PortalReportDetail => ({
  reportId,
  reportNumber: `RPT-2026-${String(reportId).padStart(5, '0')}`,
  issuedAt,
  results,
})

describe('groupResults', () => {
  it('groups by code and orders each group by issue date, whatever the report order', () => {
    const groups = groupResults([
      report(3, '2026-12-10T08:00:00Z', [result('GLU', '6.8'), result('CBC', 'Hb 14')]),
      report(1, '2026-10-12T08:00:00Z', [result('GLU', '5.4')]),
      report(2, '2026-11-02T08:00:00Z', [result('GLU', '6,4')]),
    ])

    expect(groups.map((g) => g.code).sort()).toEqual(['CBC', 'GLU'])
    const glu = groups.find((g) => g.code === 'GLU')!
    expect(glu.entries.map((e) => e.value)).toEqual(['5.4', '6,4', '6.8'])
    expect(glu.latest.value).toBe('6.8')
    expect(glu.previous?.value).toBe('6,4')
    expect(glu.difference).toBeCloseTo(0.4, 5)
    expect(glu.inRange).toBe(false)
    expect(glu.numericEntries).toHaveLength(3)
    expect(glu.latest.range).toEqual([3.9, 6.1])
  })

  it('keeps non-numeric values without a difference, range verdict or chart points', () => {
    const groups = groupResults([
      report(1, '2026-10-12T08:00:00Z', [result('BG', 'A+')]),
      report(2, '2026-11-12T08:00:00Z', [result('BG', 'A+')]),
    ])

    const bg = groups[0]
    expect(bg.entries.map((e) => e.number)).toEqual([null, null])
    expect(bg.numericEntries).toEqual([])
    expect(bg.difference).toBeUndefined()
    expect(bg.previous).toBeUndefined()
    expect(bg.inRange).toBeUndefined()
  })

  it('gives no difference when the latest value is not numeric', () => {
    const [glu] = groupResults([
      report(1, '2026-10-12T08:00:00Z', [result('GLU', '5.4')]),
      report(2, '2026-11-12T08:00:00Z', [result('GLU', 'hemolizë')]),
    ])
    expect(glu.difference).toBeUndefined()
    expect(glu.numericEntries.map((e) => e.value)).toEqual(['5.4'])
  })

  it('adds nothing for a report without results', () => {
    expect(groupResults([report(1, '2026-10-12T08:00:00Z', [])])).toEqual([])
    expect(groupResults([report(1, '2026-10-12T08:00:00Z', []), report(2, '2026-11-12T08:00:00Z', [result('GLU', '5')])])).toHaveLength(1)
  })

  it('keeps a code repeated in one report, in its order in the report', () => {
    const [glu] = groupResults([report(1, '2026-10-12T08:00:00Z', [result('GLU', '5.1'), result('GLU', '5.3')])])
    expect(glu.entries.map((e) => e.value)).toEqual(['5.1', '5.3'])
    expect(glu.difference).toBeCloseTo(0.2, 5)
  })

  it('orders results with the same date by report id', () => {
    const [glu] = groupResults([
      report(9, '2026-10-12T08:00:00Z', [result('GLU', '6.0')]),
      report(4, '2026-10-12T08:00:00Z', [result('GLU', '5.0')]),
    ])
    expect(glu.entries.map((e) => e.reportId)).toEqual([4, 9])
    expect(glu.latest.value).toBe('6.0')
  })

  it('uses the name of the latest result', () => {
    const [glu] = groupResults([
      report(1, '2026-10-12T08:00:00Z', [result('GLU', '5', { analysisTypeName: 'Glukoza (e vjetër)' })]),
      report(2, '2026-11-12T08:00:00Z', [result('GLU', '5')]),
    ])
    expect(glu.name).toBe('Glukoza')
  })
})

describe('filterHistory', () => {
  const groups = groupResults([
    report(1, '2026-10-12T08:00:00Z', [result('GLU', '5.4')]),
    report(2, '2026-12-12T08:00:00Z', [result('CBC', 'Hb 14')]),
    report(3, '2026-11-12T08:00:00Z', [result('BG', 'A+')]),
  ])

  it('finds by name or code, ignoring case and accents', () => {
    expect(filterHistory(groups, 'glu', 'latest').map((g) => g.code)).toEqual(['GLU'])
    expect(filterHistory(groups, 'plote', 'latest').map((g) => g.code)).toEqual(['CBC'])
    expect(filterHistory(groups, '  ', 'latest')).toHaveLength(3)
    expect(filterHistory(groups, 'xyz', 'latest')).toEqual([])
  })

  it('orders by the newest result or by name', () => {
    expect(filterHistory(groups, '', 'latest').map((g) => g.code)).toEqual(['CBC', 'BG', 'GLU'])
    expect(filterHistory(groups, '', 'name').map((g) => g.name)).toEqual(['Glukoza', 'Grupi i gjakut', 'Hemogram i plotë'])
  })
})

describe('formatDifference', () => {
  it('writes a signed number with a decimal comma', () => {
    expect(formatDifference(0.4000000001)).toBe('+0,4')
    expect(formatDifference(-1.25)).toBe('−1,25')
    expect(formatDifference(0)).toBe('0')
  })
})
