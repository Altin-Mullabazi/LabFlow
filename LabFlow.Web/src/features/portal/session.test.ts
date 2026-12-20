import { afterEach, describe, expect, it, vi } from 'vitest'
import { clearSession, getToken, isLoggedIn, saveSession } from './session'

afterEach(() => {
  vi.restoreAllMocks()
  vi.useRealTimers()
  clearSession()
  window.sessionStorage.clear()
})

describe('session', () => {
  it('saves, gets and clears the token', () => {
    saveSession('tok', new Date(Date.now() + 60_000).toISOString())
    expect(getToken()).toBe('tok')
    expect(isLoggedIn()).toBe(true)
    expect(window.sessionStorage.length).toBe(1)

    clearSession()
    expect(getToken()).toBeNull()
    expect(isLoggedIn()).toBe(false)
    expect(window.sessionStorage.length).toBe(0)
  })

  it('returns null for an expired token and clears it', () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-20T10:00:00Z'))
    saveSession('tok', '2026-12-20T10:15:00Z')
    expect(getToken()).toBe('tok')

    vi.setSystemTime(new Date('2026-12-20T10:15:01Z'))
    expect(getToken()).toBeNull()
    expect(window.sessionStorage.length).toBe(0)
  })

  it('reads an expiry without an offset as UTC', () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-20T10:00:00Z'))
    saveSession('tok', '2026-12-20T10:15:00')
    vi.setSystemTime(new Date('2026-12-20T10:14:59Z'))
    expect(getToken()).toBe('tok')
  })

  it('falls back to memory when storage throws', () => {
    const fail = () => {
      throw new Error('blocked')
    }
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(fail)
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(fail)
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(fail)

    saveSession('tok', new Date(Date.now() + 60_000).toISOString())
    expect(getToken()).toBe('tok')

    clearSession()
    expect(getToken()).toBeNull()
  })
})
