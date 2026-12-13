import { useState } from 'react'
import { NavLink, Outlet, useNavigate } from 'react-router'
import { canAccess, dashboardPath } from '../auth/roles'
import { signOut } from '../auth/session'
import { useAuth } from '../hooks/useAuth'
import { errorMessage } from '../services/apiClient'
import type { Role } from '../types/auth'
import { adminLinks } from '../pages/AdminDashboardPage'
import { Brand } from './PublicLayout'
import { ErrorState } from './States'

const dashboardLinks: { role: Role; label: string; path: string }[] = [
  { role: 'Employee', label: 'My workspace', path: '/dashboard/employee' },
  { role: 'Manager', label: 'Team workspace', path: '/dashboard/manager' },
  { role: 'Admin', label: 'Administration', path: '/dashboard/admin' },
]

export function WorkspaceLayout() {
  const auth = useAuth()
  const navigate = useNavigate()
  const [menuOpen, setMenuOpen] = useState(false)
  const [signingOut, setSigningOut] = useState(false)
  const [logoutError, setLogoutError] = useState('')
  if (auth.status !== 'authenticated') return null

  const user = auth.user
  const primaryRole = dashboardLinks.find(link => link.path === dashboardPath(user))?.role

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
      <header className="wbp-header navbar border-bottom bg-white px-3 px-md-4 py-3">
        <div className="container-fluid px-0 gap-2">
          <div className="d-flex align-items-center gap-2">
            <button type="button" className="navbar-toggler d-lg-none" aria-label={menuOpen ? 'Close navigation' : 'Open navigation'}
              aria-controls="workspace-navigation" aria-expanded={menuOpen} onClick={() => setMenuOpen(!menuOpen)}>
              <span className="navbar-toggler-icon" />
            </button>
            <Brand />
          </div>
          <div className="d-flex flex-wrap align-items-center gap-2">
            <span className="wbp-role d-none d-sm-inline">{primaryRole}</span>
            <button className="btn btn-sm btn-outline-secondary" type="button" disabled={signingOut} onClick={() => { void logout() }}>
              {signingOut ? 'Signing out…' : 'Sign out'}
            </button>
          </div>
        </div>
      </header>

      <div className="wbp-workspace">
        <aside id="workspace-navigation" className={`wbp-sidebar bg-white ${menuOpen ? 'd-block' : 'd-none'} d-lg-block`}>
          <nav className="nav nav-pills flex-column gap-1 p-3" aria-label="Workspace navigation"
            onKeyDown={event => { if (event.key === 'Escape') setMenuOpen(false) }}>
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
            {canAccess(user, 'Admin') && adminLinks.map(link => (
              <NavLink key={link.path} to={link.path} className="nav-link" onClick={() => setMenuOpen(false)}>{link.label}</NavLink>
            ))}
            <NavLink to="/account/password" className="nav-link wbp-account-link" onClick={() => setMenuOpen(false)}>
              Change password
            </NavLink>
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
