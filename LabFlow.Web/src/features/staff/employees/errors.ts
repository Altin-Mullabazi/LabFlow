import { ApiError } from '../../../shared/api/client'

/** Albanian messages for the refusals of the employee endpoints; anything else goes to `fallback`. */
export function employeeErrorMessage(error: unknown, fallback: (e: unknown) => string | null): string | null {
  if (error instanceof ApiError) {
    const detail = error.detail ?? ''
    if (error.status === 422 && /cannot change their own role/i.test(detail)) return 'Nuk mund ta ndryshoni rolin tuaj.'
    if (error.status === 422 && /cannot deactivate their own account/i.test(detail)) {
      return 'Nuk mund ta çaktivizoni llogarinë tuaj.'
    }
    if (error.status === 409 && /personal number/i.test(detail)) return 'Ekziston tashmë një punonjës me këtë numër personal.'
    if (error.status === 409 && /email/i.test(detail)) return 'Ekziston tashmë një punonjës me këtë email.'
  }
  return fallback(error)
}
