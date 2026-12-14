import { useState } from 'react'
import { Link, NavLink, Outlet, useNavigate } from 'react-router'
import { canAccess } from '../auth/roles'
import { signOut } from '../auth/session'
import { useAuth } from '../hooks/useAuth'
import { errorMessage } from '../services/apiClient'
import type { Role } from '../types/auth'
import { AdminIcon } from './AdminIcon'
import { AdminNavigation } from './AdminNavigation'
import { Brand } from './PublicLayout'
import { ErrorState } from './States'

const dashboardLinks: { role: Role; label: string; path: string }[] = [
  { role: 'Employee', label: 'Employee dashboard', path: '/dashboard/employee' },
  { role: 'Manager', label: 'Team workspace', path: '/dashboard/manager' },
  { role: 'Admin', label: 'Administration', path: '/dashboard/admin' },
]

export function WorkspaceLayout() {
  const auth = useAuth()
  const navigate = useNavigate()
  const [menuOpen, setMenuOpen] = useState(false)
  const [desktopMenuOpen, setDesktopMenuOpen] = useState(true)
  const [signingOut, setSigningOut] = useState(false)
  const [logoutError, setLogoutError] = useState('')
  if (auth.status !== 'authenticated') return null

  const user = auth.user
  const isAdmin = user.roles.includes('Admin')
  const firstName = user.fullName?.trim().split(/\s+/)[0]

  async function logout() {
    setSigningOut(true)
    setLogoutError('')
    try {
      await signOut()
      navigate('/login', { replace: true })
    } catch (error) {
      setLogoutError(errorMessage(error))
    } finally {
      setSigningOut(false)
    }
  }

  return (
    <>
      <a href="#workspace-content" className="visually-hidden-focusable position-absolute p-2 bg-white">Skip to content</a>
      <header className={`wbp-header navbar border-bottom bg-white px-3 px-md-4 py-3 ${isAdmin ? 'wbp-admin-header' : ''}`}>
        <div className="container-fluid px-0 gap-2">
          <div className="d-flex align-items-center gap-2">
            <button type="button" className="navbar-toggler d-lg-none" aria-label={menuOpen ? 'Close navigation' : 'Open navigation'}
              aria-controls="workspace-navigation" aria-expanded={menuOpen} onClick={() => setMenuOpen(!menuOpen)}>
              <span className="navbar-toggler-icon" />
            </button>
            {isAdmin && (
              <button type="button" className="navbar-toggler d-none d-lg-inline-flex"
                aria-label={desktopMenuOpen ? 'Close navigation' : 'Open navigation'}
                aria-controls="workspace-navigation" aria-expanded={desktopMenuOpen}
                onClick={() => setDesktopMenuOpen(!desktopMenuOpen)}>
                <span className="navbar-toggler-icon" />
              </button>
            )}
            <Brand />
          </div>
          <Link className={isAdmin ? 'wbp-admin-greeting text-break text-decoration-none' : 'btn btn-outline-primary text-break'}
            to="/account/password" onClick={() => setMenuOpen(false)}>
            {isAdmin && <AdminIcon name="profile" />}
            {firstName ? `Hello ${firstName}` : 'Account settings'}
          </Link>
        </div>
      </header>

      <div className={`wbp-workspace ${isAdmin ? 'wbp-admin-workspace' : ''} ${isAdmin && !desktopMenuOpen ? 'wbp-admin-sidebar-collapsed' : ''}`}>
        <aside id="workspace-navigation" className={`wbp-sidebar bg-white ${menuOpen ? 'd-block' : 'd-none'} ${!isAdmin || desktopMenuOpen ? 'd-lg-block' : 'd-lg-none'}`}>
          <nav className="nav nav-pills flex-column gap-1 p-3 h-100" aria-label="Workspace navigation"
            onKeyDown={event => { if (event.key === 'Escape') setMenuOpen(false) }}>
            {isAdmin ? <AdminNavigation onNavigate={() => setMenuOpen(false)} /> : <>
              {dashboardLinks.filter(link => canAccess(user, link.role)).map(link => (
                <NavLink key={link.path} to={link.path} className="nav-link" onClick={() => setMenuOpen(false)}>
                  {link.label}
                </NavLink>
              ))}
              {canAccess(user, 'Manager') && (
                <>
                  <NavLink to="/manager/bookings" className="nav-link" onClick={() => setMenuOpen(false)}>Team bookings</NavLink>
                  <NavLink to="/manager/approvals" className="nav-link" onClick={() => setMenuOpen(false)}>Booking approvals</NavLink>
                </>
              )}
              {canAccess(user, 'Employee') && (
                <>
                  <NavLink to="/availability" className="nav-link" onClick={() => setMenuOpen(false)}>Find a workspace</NavLink>
                  <NavLink to="/bookings" className="nav-link" onClick={() => setMenuOpen(false)}>My bookings</NavLink>
                  <NavLink to="/calendar" className="nav-link" onClick={() => setMenuOpen(false)}>Booking calendar</NavLink>
                  <NavLink to="/notifications" className="nav-link" onClick={() => setMenuOpen(false)}>Notifications</NavLink>
                </>
              )}
            </>}
            <div className={isAdmin ? "wbp-admin-logout mt-auto pt-3" : "mt-auto pt-3"}>
              <button className="btn nav-link w-100 text-start" type="button" disabled={signingOut}
                onClick={() => { void logout() }}>
                {isAdmin ? <AdminIcon name="logout" /> : <span className="me-2" aria-hidden="true">&#8677;</span>}
                {signingOut ? 'Logging out…' : 'Log out'}
              </button>
            </div>
          </nav>
        </aside>
        <main id="workspace-content" tabIndex={-1} className="wbp-content px-3 px-md-4 py-4 py-lg-5">
          {logoutError && <ErrorState message={logoutError} />}
          <Outlet />
        </main>
      </div>
    </>
  )
}
