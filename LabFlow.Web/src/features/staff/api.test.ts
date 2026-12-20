import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from '../../shared/api/client'
import { inFifteenMinutes, json, stubFetch } from '../portal/testUtils'
import { changePassword, signIn, signInErrorMessage, staffRequest, StaffProfileError } from './api'
import { clearSession, getProfile, getToken, saveSession } from './session'
import { testProfile } from './testData'

afterEach(() => {
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
})

const authHeader = (init?: RequestInit) => (init?.headers as Record<string, string> | undefined)?.Authorization

describe('staffRequest', () => {
  it('sends the token of the session', async () => {
    saveSession('staff.tok', inFifteenMinutes())
    const fetchMock = stubFetch(json(200, { ok: true }))

    expect(await staffRequest('/api/employees/me')).toEqual({ ok: true })
    expect(authHeader(fetchMock.mock.calls[0][1])).toBe('Bearer staff.tok')
  })

  it('clears the session on 401 and throws the error', async () => {
    saveSession('staff.tok', inFifteenMinutes())
    stubFetch(json(401, { status: 401, title: 'Unauthorized' }))

    await expect(staffRequest('/api/employees/me')).rejects.toMatchObject({ status: 401 })
    expect(getToken()).toBeNull()
  })

  it('keeps the session on 403', async () => {
    saveSession('staff.tok', inFifteenMinutes())
    stubFetch(json(403, { status: 403, title: 'Forbidden' }))

    await expect(staffRequest('/api/employees')).rejects.toMatchObject({ status: 403 })
    expect(getToken()).toBe('staff.tok')
  })

  it('throws 401 without calling the API when there is no session', async () => {
    const fetchMock = stubFetch()

    await expect(staffRequest('/api/employees/me')).rejects.toMatchObject({ status: 401 })
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('changes the password with the session token', async () => {
    saveSession('staff.tok', inFifteenMinutes())
    const fetchMock = stubFetch(new Response(null, { status: 204 }))

    await changePassword('old-pass', 'new-pass')

    expect(fetchMock.mock.calls[0][0]).toBe('/api/staff/auth/change-password')
    expect(fetchMock.mock.calls[0][1]?.body).toBe('{"currentPassword":"old-pass","newPassword":"new-pass"}')
    expect(authHeader(fetchMock.mock.calls[0][1])).toBe('Bearer staff.tok')
  })
})

describe('signIn', () => {
  it('saves the session, loads the profile with the new token and saves it', async () => {
    const fetchMock = stubFetch(json(200, { accessToken: 'staff.tok', expiresAtUtc: inFifteenMinutes() }), json(200, testProfile()))

    const profile = await signIn('arta@labflow.test', 'pw')

    expect(profile.fullName).toBe('Arta Krasniqi')
    expect(getToken()).toBe('staff.tok')
    expect(getProfile()?.role).toBe('LabEmployee')
    expect(fetchMock.mock.calls[0][0]).toBe('/api/staff/auth/login')
    expect(fetchMock.mock.calls[1][0]).toBe('/api/employees/me')
    expect(authHeader(fetchMock.mock.calls[1][1])).toBe('Bearer staff.tok')
  })

  it('clears the session when the profile cannot be loaded', async () => {
    stubFetch(json(200, { accessToken: 'staff.tok', expiresAtUtc: inFifteenMinutes() }), json(500, { title: 'Error' }))

    await expect(signIn('arta@labflow.test', 'pw')).rejects.toBeInstanceOf(StaffProfileError)
    expect(getToken()).toBeNull()
    expect(getProfile()).toBeNull()
  })
})

describe('signInErrorMessage', () => {
  it('gives one message for every 401 except a temporary lock', () => {
    const wrong = 'Email ose fjalëkalim i pasaktë.'
    expect(signInErrorMessage(new ApiError(401, 'Login failed', 'The email or password is not correct.'))).toBe(wrong)
    expect(signInErrorMessage(new ApiError(401, 'Login failed', 'The account is deactivated.'))).toBe(wrong)
    expect(
      signInErrorMessage(
        new ApiError(401, 'Login failed', 'The account is temporarily locked after failed attempts. Try again later.'),
      ),
    ).toContain('bllokuar përkohësisht')
  })

  it('names too many attempts, a profile failure and a network failure', () => {
    expect(signInErrorMessage(new ApiError(429, 'Too Many Requests'))).toBe('Shumë përpjekje. Provoni pas një minute.')
    expect(signInErrorMessage(new StaffProfileError(new Error('x')))).toContain('profili nuk u ngarkua')
    expect(signInErrorMessage(new TypeError('Failed to fetch'))).toBe('Gabim në lidhje me serverin. Provoni përsëri.')
  })
})
