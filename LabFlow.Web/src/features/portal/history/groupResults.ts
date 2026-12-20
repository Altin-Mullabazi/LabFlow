import { parseUtc } from '../api'
import type { PortalReportDetail } from '../types'
import { parseNormalRange, parseResultNumber } from './trend'

/** One result of an analysis in one report. */
export interface HistoryEntry {
  reportId: number
  reportNumber: string
  issuedAt: string
  value: string
  /** The value as a number, or null when it is not a plain number. */
  number: number | null
  unit: string | null
  normalRange: string | null
  /** The normal range when it reads as "low-high", else null. */
  range: [number, number] | null
}

/** All results of one analysis type, oldest first. */
export interface AnalysisHistory {
  code: string
  name: string
  entries: HistoryEntry[]
  latest: HistoryEntry
  /** The numeric result before the latest one, when both are numeric. */
  previous?: HistoryEntry
  /** latest.number - previous.number, when both are numeric. */
  difference?: number
  /** Whether the latest value lies in its own normal range; undefined when either does not read as a number. */
  inRange?: boolean
  /** Numeric entries, oldest first; a chart is drawn only with two or more. */
  numericEntries: HistoryEntry[]
}

export type HistorySort = 'latest' | 'name'

function time(value: string): number {
  const t = parseUtc(value).getTime()
  return Number.isNaN(t) ? 0 : t
}

/**
 * Groups the results of the reports by analysis type code. Within a group the entries are ordered by issue date, then
 * by report id, then by their position in the report (a code repeated in one report keeps both values). Reports without
 * results add nothing.
 */
export function groupResults(reports: PortalReportDetail[]): AnalysisHistory[] {
  const rows: (HistoryEntry & { code: string; name: string; order: number })[] = []
  for (const report of reports) {
    report.results.forEach((result, index) =>
      rows.push({
        code: result.analysisTypeCode,
        name: result.analysisTypeName,
        reportId: report.reportId,
        reportNumber: report.reportNumber,
        issuedAt: report.issuedAt,
        value: result.value,
        number: parseResultNumber(result.value),
        unit: result.unit,
        normalRange: result.normalRange,
        range: parseNormalRange(result.normalRange),
        order: index,
      }),
    )
  }
  rows.sort((a, b) => time(a.issuedAt) - time(b.issuedAt) || a.reportId - b.reportId || a.order - b.order)

  const byCode = new Map<string, typeof rows>()
  for (const row of rows) byCode.set(row.code, [...(byCode.get(row.code) ?? []), row])

  return [...byCode.entries()].map(([code, list]) => {
    const entries: HistoryEntry[] = list.map(({ code: _c, name: _n, order: _o, ...entry }) => entry)
    const latest = entries[entries.length - 1]
    const numericEntries = entries.filter((e) => e.number !== null)
    const previous = latest.number !== null && numericEntries.length > 1 ? numericEntries[numericEntries.length - 2] : undefined
    return {
      code,
      name: list[list.length - 1].name,
      entries,
      latest,
      previous,
      difference: previous ? latest.number! - previous.number! : undefined,
      inRange: latest.number !== null && latest.range ? latest.number >= latest.range[0] && latest.number <= latest.range[1] : undefined,
      numericEntries,
    }
  })
}

/** Filters by name or code (case and accents ignored) and orders newest result first or by name. */
export function filterHistory(groups: AnalysisHistory[], query: string, sort: HistorySort): AnalysisHistory[] {
  const needle = normalize(query.trim())
  const found = needle === '' ? [...groups] : groups.filter((g) => normalize(`${g.name} ${g.code}`).includes(needle))
  return sort === 'name'
    ? found.sort((a, b) => a.name.localeCompare(b.name, 'sq'))
    : found.sort((a, b) => time(b.latest.issuedAt) - time(a.latest.issuedAt) || a.name.localeCompare(b.name, 'sq'))
}

function normalize(text: string): string {
  return text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase()
}

/** A signed number with a decimal comma: +0,4 or −1,25. */
export function formatDifference(value: number): string {
  const text = String(Number(Math.abs(value).toFixed(3))).replace('.', ',')
  return value > 0 ? `+${text}` : value < 0 ? `−${text}` : '0'
}
