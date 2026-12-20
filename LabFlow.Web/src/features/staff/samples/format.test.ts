import { describe, expect, it } from 'vitest'
import { formatDateTime, localInputToUtcIso, toLocalInput } from './format'

describe('sample date helpers', () => {
  it('turns a datetime-local value into ISO UTC and back', () => {
    const iso = localInputToUtcIso('2026-12-20T09:30')!
    expect(iso).toMatch(/Z$/)
    expect(iso).toBe(new Date(2026, 11, 20, 9, 30).toISOString())
    expect(toLocalInput(new Date(iso))).toBe('2026-12-20T09:30')
    expect(localInputToUtcIso('')).toBeNull()
  })

  it('formats an API timestamp without a zone as UTC', () => {
    const local = new Date(Date.UTC(2026, 11, 20, 8, 5))
    const pad = (n: number) => String(n).padStart(2, '0')
    expect(formatDateTime('2026-12-20T08:05:00')).toBe(
      `${pad(local.getDate())}.${pad(local.getMonth() + 1)}.${local.getFullYear()} ${pad(local.getHours())}:${pad(local.getMinutes())}`,
    )
    expect(formatDateTime(null)).toBe('—')
  })
})
