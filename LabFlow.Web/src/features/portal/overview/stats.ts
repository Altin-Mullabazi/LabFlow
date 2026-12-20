import type { PortalRequestSummary, ReportSummary } from '../types'
import { parseUtc } from '../api'

export const analysisStatuses = ['Requested', 'SampleReceived', 'InProgress', 'Completed', 'Cancelled'] as const
export type KnownAnalysisStatus = (typeof analysisStatuses)[number]

export interface StatusCount { status: string; count: number }
export interface MonthBucket { key: string; label: string; count: number }
export interface Activity { kind: 'request' | 'report'; id: number; at: string; status: string; title: string; analyses?: string[]; reportNumber?: string }
export interface ActivityGroup { month: string; entries: Activity[] }

const monthNames = ['Jan', 'Shk', 'Mar', 'Pri', 'Maj', 'Qer', 'Kor', 'Gus', 'Sht', 'Tet', 'Nën', 'Dhj']
const openAnalysis = new Set(['Requested', 'SampleReceived', 'InProgress'])

function safeTime(value: string | null | undefined) {
  const date = value ? parseUtc(value) : new Date(0)
  return Number.isNaN(date.getTime()) ? 0 : date.getTime()
}

export function buildOverviewStats(requests: PortalRequestSummary[], reports: ReportSummary[]) {
  const analyses = requests.flatMap((request) => request.analyses)
  const statusCounts: StatusCount[] = [...analysisStatuses].map((status) => ({ status, count: analyses.filter((a) => a.status === status).length }))
  const others = [...new Set(analyses.map((a) => a.status).filter((status) => !analysisStatuses.includes(status as KnownAnalysisStatus)))]
  statusCounts.push(...others.map((status) => ({ status, count: analyses.filter((a) => a.status === status).length })))
  const issued = reports.filter((report) => report.status === 'Issued')
  const nonCancelled = analyses.filter((analysis) => analysis.status !== 'Cancelled')
  const completed = analyses.filter((analysis) => analysis.status === 'Completed').length
  return {
    issued,
    requests: requests.length,
    openRequests: requests.filter((request) => request.status === 'Registered' || request.status === 'InProgress').length,
    processing: analyses.filter((analysis) => openAnalysis.has(analysis.status)).length,
    waiting: analyses.filter((analysis) => analysis.status === 'Requested' || analysis.status === 'SampleReceived').length,
    inProgress: analyses.filter((analysis) => analysis.status === 'InProgress').length,
    completed,
    completedPercent: nonCancelled.length === 0 ? 0 : Math.round((completed / nonCancelled.length) * 100),
    statusCounts,
    recentReports: [...issued].sort((a, b) => safeTime(b.issuedAt) - safeTime(a.issuedAt)).slice(0, 3),
  }
}

/** Six calendar buckets ending in the current month, including months without requests. */
export function monthlyBuckets(requests: PortalRequestSummary[], now = new Date()): MonthBucket[] {
  const buckets: MonthBucket[] = []
  for (let offset = 5; offset >= 0; offset -= 1) {
    const date = new Date(now.getFullYear(), now.getMonth() - offset, 1)
    const key = `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}`
    buckets.push({ key, label: monthNames[date.getMonth()], count: 0 })
  }
  for (const request of requests) {
    const date = parseUtc(request.requestDate)
    if (Number.isNaN(date.getTime())) continue
    const key = `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}`
    const bucket = buckets.find((item) => item.key === key)
    if (bucket) bucket.count += 1
  }
  return buckets
}

export function mergeActivities(requests: PortalRequestSummary[], reports: ReportSummary[]): Activity[] {
  const requestItems: Activity[] = requests.map((request) => ({
    kind: 'request', id: request.requestId, at: request.requestDate, status: request.status,
    title: `Kërkesa nr. ${request.requestId}`, analyses: request.analyses.map((analysis) => analysis.analysisTypeName),
  }))
  const reportItems: Activity[] = reports.filter((report) => report.status === 'Issued' && report.issuedAt).map((report) => ({
    kind: 'report', id: report.reportId, at: report.issuedAt!, status: 'Issued',
    title: `Raporti ${report.reportNumber} u lëshua`, reportNumber: report.reportNumber,
  }))
  return [...requestItems, ...reportItems].sort((a, b) => safeTime(b.at) - safeTime(a.at) || b.id - a.id)
}

export function groupActivities(activities: Activity[]): ActivityGroup[] {
  const groups = new Map<string, Activity[]>()
  for (const activity of activities) {
    const date = parseUtc(activity.at)
    const key = Number.isNaN(date.getTime()) ? 'Pa datë' : `${monthNames[date.getMonth()]} ${date.getFullYear()}`
    groups.set(key, [...(groups.get(key) ?? []), activity])
  }
  return [...groups.entries()].map(([month, entries]) => ({ month, entries }))
}

/** The newest issued report, or undefined when there is none. */
export function newestIssued(reports: ReportSummary[]): ReportSummary | undefined {
  return [...reports].filter((r) => r.status === 'Issued').sort((a, b) => safeTime(b.issuedAt) - safeTime(a.issuedAt))[0]
}
