import { describe, expect, it } from 'vitest'
import { buildTrend, parseNormalRange, parseResultNumber } from './trend'

describe('report history trend', () => {
  it('parses comma decimals and explicit ranges only', () => {
    expect(parseResultNumber('5,4')).toBe(5.4)
    expect(parseResultNumber('Negativ')).toBeNull()
    expect(parseNormalRange('3,9 – 5,6')).toEqual([3.9, 5.6])
    expect(parseNormalRange('<5')).toBeNull()
  })
  it('orders numeric history and ignores non-numeric results', () => {
    const reports = [{ reportId: 1, reportNumber: 'R1', issuedAt: '2026-01-01T00:00:00Z', results: [{ analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', value: '5,0', unit: null, normalRange: null, interpretation: null }] }, { reportId: 2, reportNumber: 'R2', issuedAt: '2026-02-01T00:00:00Z', results: [{ analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', value: 'Negativ', unit: null, normalRange: null, interpretation: null }] }]
    const trend = buildTrend('GLU', { value: '5.4', normalRange: '3.9-5.6', issuedAt: '2026-03-01T00:00:00Z' }, reports)
    expect(trend.points.map((point) => point.value)).toEqual([5, 5.4])
    expect(trend.difference).toBeCloseTo(0.4)
    expect(trend.inRange).toBe(true)
  })
})
