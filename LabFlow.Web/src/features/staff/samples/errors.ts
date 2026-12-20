import { useCallback } from 'react'
import { useNavigate } from 'react-router'
import { ApiError } from '../../../shared/api/client'
import { isSessionEnded } from '../api'
import { staffExpiredState } from '../session'

/** The Albanian message for a failed staff call; 409 and 422 carry the detail of the server. */
export function staffErrorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 403) return 'Nuk keni leje për këtë veprim.'
    if (error.status === 404) return 'Nuk u gjet.'
    if (error.status === 409 && error.title === 'Concurrent change') return 'Të dhënat ndryshuan. Rifreskoni faqen dhe provoni përsëri.'
    if ((error.status === 409 || error.status === 422) && error.detail) return `Veprimi nuk u krye: ${error.detail}`
    if (error.status === 409) return 'Veprimi nuk u krye: konflikt me gjendjen aktuale.'
    if (error.status === 422) return 'Veprimi nuk lejohet në gjendjen aktuale.'
    if (error.status === 400) return error.detail ? `Të dhëna të pavlefshme: ${error.detail}` : 'Të dhëna të pavlefshme.'
  }
  return 'Gabim në lidhje me serverin. Provoni përsëri.'
}

/**
 * Returns a handler for failed calls: an ended session (401, already cleared by staffRequest) goes to /staff/login
 * with staffExpiredState and gives null; any other error gives its message.
 */
export function useStaffErrorHandler(): (error: unknown) => string | null {
  const navigate = useNavigate()
  return useCallback(
    (error: unknown) => {
      if (isSessionEnded(error)) {
        navigate('/staff/login', { replace: true, state: staffExpiredState })
        return null
      }
      return staffErrorMessage(error)
    },
    [navigate],
  )
}

/** True for an aborted request (the page went away), which is not an error to show. */
export function isAbort(error: unknown): boolean {
  return error instanceof DOMException && error.name === 'AbortError'
}
