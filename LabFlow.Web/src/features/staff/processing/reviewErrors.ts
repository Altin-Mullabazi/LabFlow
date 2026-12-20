import { ApiError } from '../../../shared/api/client'

/**
 * The message for a refused validation or rejection: the server answers 403 (or 422 from the domain) when the caller
 * entered the result; other 403/422 show the server's detail.
 */
export function reviewErrorMessage(error: unknown, fallback: (e: unknown) => string | null): string | null {
  if (error instanceof ApiError && (error.status === 403 || error.status === 422)) {
    if (/entered the result cannot/i.test(error.detail ?? '')) {
      return 'Nuk mund ta validoni ose refuzoni rezultatin që e keni regjistruar vetë.'
    }
    if (error.detail) return `Serveri e refuzoi veprimin: ${error.detail}`
  }
  return fallback(error)
}
