import { getMyReport, getMyReports } from '../api'
import type { PortalReportDetail, ReportSummary } from '../types'
import { parseUtc } from '../api'

export const historyReportLimit = 20

export interface LoadedDetails {
  reports: PortalReportDetail[]
  /** How many report details failed to load (ignored, but counted). */
  failed: number
}

const time = (r: ReportSummary) => (r.issuedAt ? parseUtc(r.issuedAt).getTime() || 0 : 0)

/**
 * The list of reports, then the details of up to {@link historyReportLimit} newest issued ones, in parallel. A list
 * failure rejects (so 401 can end the session); a failing detail is skipped and counted.
 */
export async function loadReportDetails(token: string, signal: AbortSignal): Promise<LoadedDetails> {
  const list = await getMyReports(token, signal)
  const newest = list
    .filter((r) => r.status === 'Issued')
    .sort((a, b) => time(b) - time(a))
    .slice(0, historyReportLimit)
  const settled = await Promise.allSettled(newest.map((r) => getMyReport(r.reportId, token, signal)))
  const reports = settled.flatMap((s) => (s.status === 'fulfilled' ? [s.value] : []))
  return { reports, failed: settled.length - reports.length }
}
