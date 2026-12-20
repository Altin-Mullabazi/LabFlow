import { parseUtc } from '../session'

const pad = (n: number) => String(n).padStart(2, '0')

/** Formats an API timestamp in local time as dd.MM.yyyy HH:mm; '—' when missing or invalid. */
export function formatDateTime(value: string | null | undefined): string {
  if (!value) return '—'
  const date = parseUtc(value)
  if (Number.isNaN(date.getTime())) return '—'
  return `${pad(date.getDate())}.${pad(date.getMonth() + 1)}.${date.getFullYear()} ${pad(date.getHours())}:${pad(date.getMinutes())}`
}

/** A Date as the value of a datetime-local input (local time, minutes). */
export function toLocalInput(date: Date): string {
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`
}

/** The value of a datetime-local input (local time) as an ISO 8601 UTC timestamp; null when invalid. */
export function localInputToUtcIso(value: string): string | null {
  const date = new Date(value)
  return Number.isNaN(date.getTime()) ? null : date.toISOString()
}
