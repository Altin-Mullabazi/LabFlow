import type { PortalReportDetail } from '../types'
import { parseUtc } from '../api'

export interface TrendPoint { value: number; raw: string; issuedAt: string }
export interface Trend { points: TrendPoint[]; previous?: TrendPoint; difference?: number; inRange?: boolean }

/** Accepts laboratory decimal values with either a comma or a dot, and rejects mixed text. */
export function parseResultNumber(value: string | null | undefined): number | null {
  if (!value || !/^[-+]?\d+(?:[.,]\d+)?$/.test(value.trim())) return null
  const number = Number(value.trim().replace(',', '.'))
  return Number.isFinite(number) ? number : null
}

/** Parses only an explicit lower-upper range, never inequalities such as <5. */
export function parseNormalRange(value: string | null | undefined): [number, number] | null {
  if (!value) return null
  const match = value.trim().match(/^([-+]?\d+(?:[.,]\d+)?)\s*(?:-|–)\s*([-+]?\d+(?:[.,]\d+)?)$/)
  if (!match) return null
  const low = parseResultNumber(match[1]); const high = parseResultNumber(match[2])
  return low === null || high === null ? null : [low, high]
}

export function buildTrend(code: string, current: { value: string; normalRange: string | null; issuedAt: string }, reports: PortalReportDetail[]): Trend {
  const points: TrendPoint[] = reports.flatMap((report) => report.results.filter((result) => result.analysisTypeCode === code).map((result) => {
    const value = parseResultNumber(result.value)
    return value === null ? null : { value, raw: result.value, issuedAt: report.issuedAt }
  })).filter((point): point is TrendPoint => point !== null)
  const currentValue = parseResultNumber(current.value)
  if (currentValue !== null) points.push({ value: currentValue, raw: current.value, issuedAt: current.issuedAt })
  points.sort((a, b) => parseUtc(a.issuedAt).getTime() - parseUtc(b.issuedAt).getTime())
  const currentPoint = points.at(-1)
  const previous = points.length > 1 ? points.at(-2) : undefined
  const difference = currentPoint && previous ? currentPoint.value - previous.value : undefined
  const range = parseNormalRange(current.normalRange)
  return { points: points.slice(-6), previous, difference, inRange: currentPoint && range ? currentPoint.value >= range[0] && currentPoint.value <= range[1] : undefined }
}
