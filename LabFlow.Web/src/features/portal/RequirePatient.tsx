import { useEffect, type ReactNode } from 'react'
import { Navigate, useNavigate } from 'react-router'
import { clearSession, expiredState, getExpiry } from './session'

/** Shows its children only to a signed-in patient, and logs out when the token expires. */
export function RequirePatient({ children }: { children: ReactNode }) {
  const navigate = useNavigate()
  const expiry = getExpiry()

  useEffect(() => {
    if (expiry === null) return
    const timer = window.setTimeout(() => {
      clearSession()
      navigate('/portal/login', { replace: true, state: expiredState })
    }, Math.max(0, expiry - Date.now()))
    return () => window.clearTimeout(timer)
  }, [expiry, navigate])

  if (expiry === null) return <Navigate to="/portal/login" replace />
  return <>{children}</>
}
