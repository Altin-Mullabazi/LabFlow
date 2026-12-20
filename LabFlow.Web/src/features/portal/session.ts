import { parseUtc } from './api'

/** The patient session: the access token and its expiry. Kept in sessionStorage, or in memory when storage fails. */
interface StoredSession {
  token: string
  expiresAt: number
}

/** State given to /portal when the session ended, so the login page can say why. */
export const expiredState = { expired: true }

const key = 'labflow.portal.session'
let memory: StoredSession | null = null

function read(): StoredSession | null {
  try {
    const raw = window.sessionStorage.getItem(key)
    if (raw !== null) return JSON.parse(raw) as StoredSession
  } catch {
    // Storage unavailable or corrupt: fall back to memory.
  }
  return memory
}

export function saveSession(token: string, expiresAtUtc: string): void {
  const session: StoredSession = { token, expiresAt: parseUtc(expiresAtUtc).getTime() }
  memory = session
  try {
    window.sessionStorage.setItem(key, JSON.stringify(session))
  } catch {
    // Memory keeps the session.
  }
}

export function clearSession(): void {
  memory = null
  try {
    window.sessionStorage.removeItem(key)
  } catch {
    // Nothing stored.
  }
}

/** The expiry in epoch milliseconds of a valid session, or null. */
export function getExpiry(): number | null {
  const session = read()
  if (!session || typeof session.token !== 'string' || !(session.expiresAt > Date.now())) {
    if (session) clearSession()
    return null
  }
  return session.expiresAt
}

/** The token of a valid session, or null; an expired session is cleared. */
export function getToken(): string | null {
  return getExpiry() === null ? null : (read()?.token ?? null)
}

export function isLoggedIn(): boolean {
  return getToken() !== null
}
