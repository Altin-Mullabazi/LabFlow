import { ApiError, apiRequest, type RequestOptions } from '../../shared/api/client'
import { clearSession, getToken, saveProfile, saveSession } from './session'
import type { StaffAuthToken, StaffProfile } from './types'

/** Thrown by {@link signIn} when the login worked but the profile could not be loaded; the session is cleared. */
export class StaffProfileError extends Error {
  constructor(cause: unknown) {
    super('The staff profile could not be loaded.', { cause })
    this.name = 'StaffProfileError'
  }
}

/** True for the error of an ended session: {@link staffRequest} has already cleared it. */
export function isSessionEnded(error: unknown): boolean {
  return error instanceof ApiError && error.status === 401
}

/**
 * Calls LabFlow.Api with the token of the staff session (the `token` option of apiRequest). A 401 clears the session
 * and is thrown as it is; pages catch it and go to /staff/login with staffExpiredState. Without a session it throws
 * the same 401 without calling the API.
 */
export async function staffRequest<T>(path: string, options: Omit<RequestOptions, 'token'> = {}): Promise<T> {
  const token = getToken()
  if (token === null) {
    clearSession()
    throw new ApiError(401, 'Unauthorized', 'There is no staff session.')
  }

  try {
    return await apiRequest<T>(path, { ...options, token })
  } catch (error) {
    if (isSessionEnded(error)) clearSession()
    throw error
  }
}

/** POST /api/staff/auth/login. A 401 means wrong credentials, a deactivated or a temporarily locked account. */
export function staffLogin(email: string, password: string): Promise<StaffAuthToken> {
  return apiRequest<StaffAuthToken>('/api/staff/auth/login', { method: 'POST', body: { email, password } })
}

/** GET /api/employees/me with the given token. */
export function getMyProfile(token: string, signal?: AbortSignal): Promise<StaffProfile> {
  return apiRequest<StaffProfile>('/api/employees/me', { token, signal })
}

/** POST /api/staff/auth/change-password for the signed-in staff member. */
export function changePassword(currentPassword: string, newPassword: string): Promise<void> {
  return staffRequest<void>('/api/staff/auth/change-password', {
    method: 'POST',
    body: { currentPassword, newPassword },
  })
}

/**
 * Logs in, saves the session, then loads and saves the profile. If the profile fails the session is cleared and a
 * {@link StaffProfileError} is thrown; a failed login throws the ApiError of the API.
 */
export async function signIn(email: string, password: string): Promise<StaffProfile> {
  const auth = await staffLogin(email, password)
  saveSession(auth.accessToken, auth.expiresAtUtc)
  try {
    const profile = await getMyProfile(auth.accessToken)
    saveProfile(profile)
    return profile
  } catch (error) {
    clearSession()
    throw new StaffProfileError(error)
  }
}

/** The Albanian message for a failed sign-in; it never says whether the email or the password was wrong. */
export function signInErrorMessage(error: unknown): string {
  if (error instanceof StaffProfileError) return 'Hyrja u krye, por profili nuk u ngarkua. Provoni përsëri.'
  if (error instanceof ApiError && error.status === 401) {
    return /temporarily locked/i.test(error.detail ?? '')
      ? 'Llogaria është e bllokuar përkohësisht pas disa përpjekjeve të dështuara. Provoni më vonë.'
      : 'Email ose fjalëkalim i pasaktë.'
  }
  if (error instanceof ApiError && error.status === 429) return 'Shumë përpjekje. Provoni pas një minute.'
  return 'Gabim në lidhje me serverin. Provoni përsëri.'
}
