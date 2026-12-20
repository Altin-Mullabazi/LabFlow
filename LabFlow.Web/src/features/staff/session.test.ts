import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  clearSession,
  getExpiry,
  getProfile,
  getRole,
  getToken,
  isLoggedIn,
  saveProfile,
  saveSession,
  staffExpiredState,
} from './session'
import { testProfile } from './testData'

afterEach(() => {
  vi.restoreAllMocks()
  vi.useRealTimers()
  clearSession()
  window.sessionStorage.clear()
})

describe('staff session', () => {
  it('saves, gets and clears the token, the expiry and the profile', () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-20T10:00:00Z'))
    saveSession('staff.tok', '2026-12-20T10:30:00Z')
    saveProfile(testProfile({ role: 'Technician' }))

    expect(getToken()).toBe('staff.tok')
    expect(isLoggedIn()).toBe(true)
    expect(getExpiry()).toBe(Date.parse('2026-12-20T10:30:00Z'))
    expect(getProfile()?.employeeId).toBe(7)
    expect(getRole()).toBe('Technician')
    expect(window.sessionStorage.length).toBe(2)

    clearSession()
    expect(getToken()).toBeNull()
    expect(isLoggedIn()).toBe(false)
    expect(getProfile()).toBeNull()
    expect(getRole()).toBeNull()
    expect(window.sessionStorage.length).toBe(0)
  })

  it('clears the token and the profile when the token expires', () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-20T10:00:00Z'))
    saveSession('staff.tok', '2026-12-20T10:15:00')
    saveProfile(testProfile())

    vi.setSystemTime(new Date('2026-12-20T10:14:59Z'))
    expect(getToken()).toBe('staff.tok')

    vi.setSystemTime(new Date('2026-12-20T10:15:01Z'))
    expect(getProfile()).toBeNull()
    expect(getToken()).toBeNull()
    expect(window.sessionStorage.length).toBe(0)
  })

  it('drops the profile of an earlier session when a new token is saved', () => {
    saveSession('first', new Date(Date.now() + 60_000).toISOString())
    saveProfile(testProfile())
    saveSession('second', new Date(Date.now() + 60_000).toISOString())

    expect(getToken()).toBe('second')
    expect(getProfile()).toBeNull()
  })

  it('takes the role only from the profile, never from the token', () => {
    // A token whose payload claims a role: it is ignored.
    const payload = btoa(JSON.stringify({ sub: '7', role: 'Administrator' }))
    saveSession(`h.${payload}.s`, new Date(Date.now() + 60_000).toISOString())
    expect(getRole()).toBeNull()

    saveProfile(testProfile({ role: 'Technician' }))
    expect(getRole()).toBe('Technician')
  })

  it('falls back to memory when storage throws', () => {
    const fail = () => {
      throw new Error('blocked')
    }
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(fail)
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(fail)
    vi.spyOn(Storage.prototype, 'removeItem').mockImplementation(fail)

    saveSession('staff.tok', new Date(Date.now() + 60_000).toISOString())
    saveProfile(testProfile())
    expect(getToken()).toBe('staff.tok')
    expect(getRole()).toBe('LabEmployee')

    clearSession()
    expect(getToken()).toBeNull()
    expect(getProfile()).toBeNull()
  })

  it('exports the expired state for the login page', () => {
    expect(staffExpiredState).toEqual({ expired: true })
  })
})
