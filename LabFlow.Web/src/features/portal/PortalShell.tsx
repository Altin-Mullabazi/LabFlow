import { NavLink, Outlet, useNavigate } from 'react-router'
import { LogoutIcon } from '../../shared/icons'
import { SessionWarning } from './SessionWarning'
import { clearSession } from './session'
import './portal.css'

/** The frame of the protected portal pages: title, tabs and "Dil". */
export function PortalShell() {
  const navigate = useNavigate()

  function logOut() {
    clearSession()
    navigate('/portal/login', { replace: true })
  }

  return (
    <div className="portal-shell">
      <div className="portal-shell-header">
        <p className="portal-shell-title">Portali i pacientit</p>
        <button type="button" className="btn btn-secondary btn-sm" onClick={logOut}>
          <LogoutIcon />
          Dil
        </button>
      </div>
      <nav className="portal-tabs" aria-label="Portali i pacientit">
        <NavLink to="/portal" end>
          Përmbledhje
        </NavLink>
        <NavLink to="/portal/reports">Raportet e mia</NavLink>
        <NavLink to="/portal/requests">Analizat e mia</NavLink>
        <NavLink to="/portal/history">Historiku i analizave</NavLink>
      </nav>
      <SessionWarning onLogOut={logOut} />
      <Outlet />
    </div>
  )
}
