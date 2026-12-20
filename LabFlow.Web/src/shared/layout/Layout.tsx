import { NavLink, Outlet } from 'react-router'

/** The page shell: header with navigation, and the current page below. */
export function Layout() {
  return (
    <>
      <header className="header">
        <span className="brand">LabFlow</span>
        <nav className="nav">
          <NavLink to="/" end>
            Kryefaqja
          </NavLink>
          <NavLink to="/portal">Portali i pacientit</NavLink>
          <NavLink to="/staff">Stafi</NavLink>
        </nav>
      </header>
      <main className="main">
        <Outlet />
      </main>
    </>
  )
}
