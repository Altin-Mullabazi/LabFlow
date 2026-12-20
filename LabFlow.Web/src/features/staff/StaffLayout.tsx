import { NavLink, Outlet, useNavigate } from 'react-router'
import { LogoutIcon } from '../../shared/icons'
import { navItemsFor, staffNavItems } from './nav'
import { roleLabel } from './roles'
import { clearSession, getProfile } from './session'
import './staff.css'

/** The frame of the staff pages inside the shared Layout: title, user, "Dil" and the navigation of staffNavItems. */
export function StaffLayout() {
  const navigate = useNavigate()
  const profile = getProfile()
  const items = navItemsFor(profile?.role ?? null, staffNavItems)

  function logOut() {
    clearSession()
    navigate('/staff/login', { replace: true })
  }

  return (
    <div className="staff-shell">
      <div className="staff-shell-header">
        <p className="staff-kicker">Stafi i laboratorit</p>
        <div className="staff-user">
          {profile && (
            <p>
              <span className="staff-user-name">{profile.fullName}</span>{' '}
              <span className="badge badge-info">{roleLabel(profile.role)}</span>
            </p>
          )}
          <button type="button" className="btn btn-secondary btn-sm" onClick={logOut}>
            <LogoutIcon />
            Dil
          </button>
        </div>
      </div>
      <nav className="staff-nav" aria-label="Navigimi i stafit">
        {items.map((item) => (
          <NavLink key={item.to} to={item.to} end={item.to === '/staff'}>
            {item.label}
          </NavLink>
        ))}
      </nav>
      <Outlet />
    </div>
  )
}
