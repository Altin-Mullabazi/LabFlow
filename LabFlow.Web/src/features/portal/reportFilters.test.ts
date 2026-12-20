import { describe, expect, it } from 'vitest'
import { emptyReportFilter, filterReports, isFiltered, reportYears } from './reportFilters'
import type { ReportSummary } from './types'

const report = (reportId: number, reportNumber: string, issuedAt: string | null): ReportSummary => ({
  reportId,
  reportNumber,
  status: 'Issued',
  issuedAt,
})

const reports = [
  report(1, 'RPT-2025-00001', '2025-06-01T10:00:00Z'),
  report(3, 'RPT-2026-00003', '2026-12-10T10:00:00Z'),
  report(2, 'RPT-2026-00002', '2026-03-15T10:00:00Z'),
  report(4, 'RPT-2026-00004', null),
]

describe('reportFilters', () => {
  it('lists the real years, newest first', () => {
    expect(reportYears(reports)).toEqual(['2026', '2025'])
    expect(reportYears([])).toEqual([])
  })

  it('without filters keeps every report, newest first and undated last', () => {
    expect(filterReports(reports, emptyReportFilter).map((r) => r.reportId)).toEqual([3, 2, 1, 4])
  })

  it('orders oldest first on request', () => {
    expect(filterReports(reports, { ...emptyReportFilter, order: 'oldest' }).map((r) => r.reportId)).toEqual([1, 2, 3, 4])
  })

  it('searches the report number, case and spaces ignored', () => {
    expect(filterReports(reports, { ...emptyReportFilter, query: ' rpt-2026-0000 ' }).map((r) => r.reportId)).toEqual([3, 2, 4])
    expect(filterReports(reports, { ...emptyReportFilter, query: '00001' }).map((r) => r.reportId)).toEqual([1])
    expect(filterReports(reports, { ...emptyReportFilter, query: 'nope' })).toEqual([])
  })

  it('filters by year and combines with the search', () => {
    expect(filterReports(reports, { ...emptyReportFilter, year: '2025' }).map((r) => r.reportId)).toEqual([1])
    expect(filterReports(reports, { query: '3', year: '2026', order: 'newest' }).map((r) => r.reportId)).toEqual([3])
  })

  it('does not change the given list', () => {
    const copy = [...reports]
    filterReports(reports, { ...emptyReportFilter, order: 'oldest' })
    expect(reports).toEqual(copy)
  })

  it('knows when a filter is active', () => {
    expect(isFiltered(emptyReportFilter)).toBe(false)
    expect(isFiltered({ ...emptyReportFilter, query: ' ' })).toBe(false)
    expect(isFiltered({ ...emptyReportFilter, year: '2026' })).toBe(true)
    expect(isFiltered({ ...emptyReportFilter, order: 'oldest' })).toBe(true)
  })
})
