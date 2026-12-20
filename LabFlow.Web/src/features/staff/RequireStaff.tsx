import { useEffect, type ReactNode } from 'react'
import { Navigate, useNavigate } from 'react-router'
import { usePageTitle } from '../../shared/usePageTitle'
import { clearSession, getExpiry, getProfile, staffExpiredState } from './session'

/**
 * Shows its children only to a signed-in staff member (a valid token and a loaded profile), and logs out when the
 * token expires. With allowedRoles, another role sees a "no permission" page instead of a silent redirect.
 */
export function RequireStaff({ children, allowedRoles }: { children: ReactNode; allowedRoles?: string[] }) {
  const navigate = useNavigate()
  const expiry = getExpiry()
  const profile = expiry === null ? null : getProfile()

  useEffect(() => {
    if (expiry === null) return
    const timer = window.setTimeout(() => {
      clearSession()
      navigate('/staff/login', { replace: true, state: staffExpiredState })
    }, Math.max(0, expiry - Date.now()))
    return () => window.clearTimeout(timer)
  }, [expiry, navigate])

  if (profile === null) {
    // A token without a profile is not a usable session.
    if (expiry !== null) clearSession()
    return <Navigate to="/staff/login" replace />
  }
  if (allowedRoles && !allowedRoles.includes(profile.role)) return <NoPermission />
  return <>{children}</>
}

function NoPermission() {
  usePageTitle('Pa leje')
  return (
    <section className="card stack" aria-labelledby="no-permission-title">
      <h1 id="no-permission-title" className="page-title">
        Nuk keni leje për këtë faqe
      </h1>
      <p className="muted">Kjo faqe është vetëm për role të tjera të stafit.</p>
    </section>
  )
}
