import { parseUtc } from './api'
import type { ReportSummary } from './types'

export type ReportOrder = 'newest' | 'oldest'

export interface ReportFilter {
  /** Part of the report number, case ignored. */
  query: string
  /** A year, or '' for all years. */
  year: string
  order: ReportOrder
}

export const emptyReportFilter: ReportFilter = { query: '', year: '', order: 'newest' }

function issued(report: ReportSummary): Date | null {
  if (!report.issuedAt) return null
  const date = parseUtc(report.issuedAt)
  return Number.isNaN(date.getTime()) ? null : date
}

/** The years in which reports were issued, newest first. */
export function reportYears(reports: ReportSummary[]): string[] {
  const years = new Set(reports.map(issued).filter((d): d is Date => d !== null).map((d) => String(d.getFullYear())))
  return [...years].sort((a, b) => Number(b) - Number(a))
}

/** The reports that match the filter, in the chosen order (reports without a date last). */
export function filterReports(reports: ReportSummary[], filter: ReportFilter): ReportSummary[] {
  const query = filter.query.trim().toLowerCase()
  const found = reports.filter((report) => {
    if (query && !report.reportNumber.toLowerCase().includes(query)) return false
    if (filter.year && String(issued(report)?.getFullYear() ?? '') !== filter.year) return false
    return true
  })
  const sign = filter.order === 'newest' ? -1 : 1
  return found.sort((a, b) => {
    const da = issued(a)?.getTime()
    const db = issued(b)?.getTime()
    if (da === undefined || db === undefined) return da === undefined ? (db === undefined ? 0 : 1) : -1
    return sign * (da - db) || sign * (a.reportId - b.reportId)
  })
}

export const isFiltered = (filter: ReportFilter) => filter.query.trim() !== '' || filter.year !== '' || filter.order !== 'newest'
