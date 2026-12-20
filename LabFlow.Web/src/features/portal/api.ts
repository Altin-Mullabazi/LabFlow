import { apiRequest } from '../../shared/api/client'
import type { AuthToken, PortalReportDetail, PortalRequestSummary, ReportSummary } from './types'

/** Asks for an SMS code. The API always answers 202, whether or not the number exists. */
export function requestOtp(personalNumber: string): Promise<void> {
  return apiRequest<void>('/api/portal/otp', { method: 'POST', body: { personalNumber } })
}

/** Exchanges the SMS code for a patient token; every failure is a 403. */
export function verifyOtp(personalNumber: string, code: string): Promise<AuthToken> {
  return apiRequest<AuthToken>('/api/portal/otp/verify', { method: 'POST', body: { personalNumber, code } })
}

export function getMyReports(token: string, signal?: AbortSignal): Promise<ReportSummary[]> {
  return apiRequest<ReportSummary[]>('/api/portal/reports', { token, signal })
}

export function getMyReport(id: number, token: string, signal?: AbortSignal): Promise<PortalReportDetail> {
  return apiRequest<PortalReportDetail>(`/api/portal/reports/${id}`, { token, signal })
}

export function getMyRequests(token: string, signal?: AbortSignal): Promise<PortalRequestSummary[]> {
  return apiRequest<PortalRequestSummary[]>('/api/portal/requests', { token, signal })
}

/** Parses an API timestamp as UTC; a value without an offset is UTC too. */
export function parseUtc(value: string): Date {
  const hasZone = /(Z|[+-]\d{2}:?\d{2})$/i.test(value)
  return new Date(hasZone ? value : `${value}Z`)
}

const dateTimeFormat = new Intl.DateTimeFormat('en-GB', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  hourCycle: 'h23',
})

/** Formats an API timestamp in local time as dd.MM.yyyy HH:mm. */
export function formatDateTime(value: string | null): string {
  if (!value) return '—'
  const date = parseUtc(value)
  if (Number.isNaN(date.getTime())) return '—'
  const part = (type: Intl.DateTimeFormatPartTypes) =>
    dateTimeFormat.formatToParts(date).find((p) => p.type === type)?.value ?? ''
  return `${part('day')}.${part('month')}.${part('year')} ${part('hour')}:${part('minute')}`
}
