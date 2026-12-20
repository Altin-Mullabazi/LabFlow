import type { StaffProfile } from './types'

/**
 * The staff session: the access token, its expiry and the profile loaded after login (GET /api/employees/me).
 * Kept in sessionStorage, or in memory when storage fails. The role and the employee id come from the profile:
 * they are never read from the token, which carries only the subject.
 */
interface StoredSession {
  token: string
  expiresAt: number
}

/** State given to /staff/login when the session ended, so the login page can say why. */
export const staffExpiredState = { expired: true }

const sessionKey = 'labflow.staff.session'
const profileKey = 'labflow.staff.profile'
let memorySession: StoredSession | null = null
let memoryProfile: StaffProfile | null = null

function read<T>(key: string, fallback: T | null): T | null {
  try {
    const raw = window.sessionStorage.getItem(key)
    if (raw !== null) return JSON.parse(raw) as T
  } catch {
    // Storage unavailable or corrupt: fall back to memory.
  }
  return fallback
}

function write(key: string, value: unknown): void {
  try {
    window.sessionStorage.setItem(key, JSON.stringify(value))
  } catch {
    // Memory keeps the value.
  }
}

function remove(key: string): void {
  try {
    window.sessionStorage.removeItem(key)
  } catch {
    // Nothing stored.
  }
}

/** Parses an API timestamp as UTC; a value without an offset is UTC too. */
export function parseUtc(value: string): Date {
  const hasZone = /(Z|[+-]\d{2}:?\d{2})$/i.test(value)
  return new Date(hasZone ? value : `${value}Z`)
}

/** Saves a new token; a profile of an earlier session is dropped. */
export function saveSession(token: string, expiresAtUtc: string): void {
  const session: StoredSession = { token, expiresAt: parseUtc(expiresAtUtc).getTime() }
  memorySession = session
  memoryProfile = null
  remove(profileKey)
  write(sessionKey, session)
}

/** Ends the session: token, expiry and profile. */
export function clearSession(): void {
  memorySession = null
  memoryProfile = null
  remove(sessionKey)
  remove(profileKey)
}

/** The expiry in epoch milliseconds of a valid session, or null; an expired session is cleared. */
export function getExpiry(): number | null {
  const session = read<StoredSession>(sessionKey, memorySession)
  if (!session || typeof session.token !== 'string' || !(session.expiresAt > Date.now())) {
    if (session) clearSession()
    return null
  }
  return session.expiresAt
}

/** The token of a valid session, or null. */
export function getToken(): string | null {
  return getExpiry() === null ? null : (read<StoredSession>(sessionKey, memorySession)?.token ?? null)
}

export function isLoggedIn(): boolean {
  return getToken() !== null
}

/** Keeps the profile of the signed-in staff member for this session. */
export function saveProfile(profile: StaffProfile): void {
  memoryProfile = profile
  write(profileKey, profile)
}

/** The profile of a valid session, or null. */
export function getProfile(): StaffProfile | null {
  if (getExpiry() === null) return null
  return read<StaffProfile>(profileKey, memoryProfile)
}

/** The role of the signed-in staff member, from the profile; null without one. */
export function getRole(): string | null {
  return getProfile()?.role ?? null
}
