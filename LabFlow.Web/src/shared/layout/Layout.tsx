import { useEffect, useState } from 'react'
import { Link, NavLink, Outlet } from 'react-router'
import { useApiStatus } from '../api/useApiStatus'
import { CloseIcon, LogoMark, MenuIcon } from '../icons'

const navId = 'main-navigation'

/** The page shell: skip link, sticky header with navigation (collapsible on narrow screens), content and footer. */
export function Layout() {
  const [menuOpen, setMenuOpen] = useState(false)

  useEffect(() => {
    if (!menuOpen) return
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setMenuOpen(false)
    }
    document.addEventListener('keydown', onKeyDown)
    return () => document.removeEventListener('keydown', onKeyDown)
  }, [menuOpen])

  const close = () => setMenuOpen(false)

  return (
    <div className="app">
      <a className="skip-link" href="#content">
        Kalo te përmbajtja
      </a>
      <header className="site-header">
        <div className="site-header-inner">
          <Link to="/" className="brand" onClick={close}>
            <LogoMark className="brand-mark" />
            <span className="brand-text"><span>LabFlow</span><small>Portali i laboratorit</small></span>
          </Link>
          <button
            type="button"
            className="btn btn-ghost menu-button"
            aria-expanded={menuOpen}
            aria-controls={navId}
            onClick={() => setMenuOpen((open) => !open)}
          >
            {menuOpen ? <CloseIcon /> : <MenuIcon />}
            Menu
          </button>
          <nav id={navId} className={menuOpen ? 'site-nav open' : 'site-nav'} aria-label="Navigimi kryesor">
            <NavLink to="/" end onClick={close}>
              Kryefaqja
            </NavLink>
            <NavLink to="/portal" className="patient-nav-link" onClick={close}>
              Portali i pacientit
            </NavLink>
            <NavLink to="/staff" className="staff-nav-link" onClick={close}>
              Stafi
            </NavLink>
          </nav>
        </div>
      </header>
      <main id="content" className="site-main" tabIndex={-1}>
        <Outlet />
      </main>
      <Footer />
    </div>
  )
}

function Footer() {
  const { status, retry } = useApiStatus()
  return (
    <footer className="site-footer">
      <div className="site-footer-inner">
        <p>LabFlow · Sistem për menaxhimin e laboratorit mjekësor · Kolegji UBT</p>
        <p className={`api-status api-status-${status}`} role="status">
          <span className="api-dot" aria-hidden="true" />
          {status === 'checking' && 'Duke kontrolluar API-n…'}
          {status === 'ready' && 'API gati'}
          {status === 'down' && (
            <>
              API nuk përgjigjet{' '}
              <button type="button" className="link-button" onClick={retry}>
                Provo përsëri
              </button>
            </>
          )}
        </p>
      </div>
    </footer>
  )
}
