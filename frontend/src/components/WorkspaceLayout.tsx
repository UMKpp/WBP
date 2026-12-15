import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, NavLink, Outlet, useNavigate } from 'react-router'
import { canAccess } from '../auth/roles'
import { signOut } from '../auth/session'
import { useAuth } from '../hooks/useAuth'
import { errorMessage } from '../services/apiClient'
import { getNotifications } from '../services/bookingApi'
import type { Role } from '../types/auth'
import { WorkspaceIcon, type WorkspaceIconName } from './WorkspaceIcon'
import { AdminNavigation } from './AdminNavigation'
import { Brand } from './PublicLayout'
import { ErrorState } from './States'

const dashboardLinks: { role: Role; label: string; path: string; icon: WorkspaceIconName }[] = [
  { role: 'Employee', label: 'Dashboard', path: '/dashboard/employee', icon: 'dashboard' },
  { role: 'Manager', label: 'Team workspace', path: '/dashboard/manager', icon: 'users' },
  { role: 'Admin', label: 'Administration', path: '/dashboard/admin', icon: 'dashboard' },
]

export function WorkspaceLayout() {
  const auth = useAuth()
  const navigate = useNavigate()
  const [menuOpen, setMenuOpen] = useState(false)
  const [desktopMenuOpen, setDesktopMenuOpen] = useState(true)
  const [signingOut, setSigningOut] = useState(false)
  const [logoutError, setLogoutError] = useState('')
  const isAdmin = auth.status === 'authenticated' && auth.user.roles.includes('Admin')
  const unreadNotifications = useQuery({
    queryKey: ['notifications', 1, true],
    queryFn: ({ signal }) => getNotifications(1, true, signal),
    enabled: auth.status === 'authenticated' && !isAdmin,
    refetchInterval: 30_000,
  })
  const unreadCount = unreadNotifications.data?.totalCount ?? 0

  if (auth.status !== 'authenticated') return null

  const user = auth.user
  const useDashboardTheme = isAdmin || !canAccess(user, 'Manager')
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
    <div className="wbp-workspace-layout">
      <a href="#workspace-content" className="wbp-workspace-skip visually-hidden-focusable position-absolute p-2 bg-white">Skip to content</a>
      <header className={`wbp-header wbp-workspace-header navbar border-bottom bg-white px-3 px-md-4 py-3 ${useDashboardTheme ? 'wbp-dashboard-header' : ''}`}>
        <div className="container-fluid px-0 gap-2">
          <div className="d-flex align-items-center gap-2">
            <button type="button" className="navbar-toggler d-lg-none" aria-label={menuOpen ? 'Close navigation' : 'Open navigation'}
              aria-controls="workspace-navigation" aria-expanded={menuOpen} onClick={() => setMenuOpen(!menuOpen)}>
              <WorkspaceIcon name="menu" />
            </button>
            <button type="button" className="navbar-toggler d-none d-lg-inline-flex"
              aria-label={desktopMenuOpen ? 'Close navigation' : 'Open navigation'}
              aria-controls="workspace-navigation" aria-expanded={desktopMenuOpen}
              onClick={() => setDesktopMenuOpen(!desktopMenuOpen)}>
              <WorkspaceIcon name="menu" />
            </button>
            <Brand />
          </div>
          <Link className={`wbp-workspace-greeting ${useDashboardTheme ? 'wbp-dashboard-greeting text-decoration-none' : 'btn btn-outline-primary'}`}
            to="/account/password" onClick={() => setMenuOpen(false)}>
            <WorkspaceIcon name="profile" />
            <span className="text-truncate">{firstName ? `Hello ${firstName}!` : 'Hello'}</span>
          </Link>
        </div>
      </header>

      <div className={`wbp-workspace ${useDashboardTheme ? 'wbp-dashboard-workspace' : ''} ${!desktopMenuOpen ? 'wbp-workspace-sidebar-collapsed' : ''}`}>
        {menuOpen && <div className="wbp-sidebar-backdrop d-lg-none" aria-hidden="true" onClick={() => setMenuOpen(false)} />}
        <aside id="workspace-navigation" className={`wbp-sidebar bg-white ${menuOpen ? 'd-block' : 'd-none'} ${desktopMenuOpen ? 'd-lg-block' : 'd-lg-none'}`}>
          <nav className="nav nav-pills flex-column gap-1 p-3 h-100" aria-label="Workspace navigation"
            onKeyDown={event => { if (event.key === 'Escape') setMenuOpen(false) }}>
            {isAdmin ? <AdminNavigation onNavigate={() => setMenuOpen(false)} /> : <>
              {dashboardLinks.filter(link => canAccess(user, link.role)).map(link => (
                <NavLink key={link.path} to={link.path} className="nav-link" onClick={() => setMenuOpen(false)}>
                  <WorkspaceIcon name={link.icon} /> {link.label}
                </NavLink>
              ))}
              {canAccess(user, 'Manager') && (
                <>
                  <NavLink to="/manager/bookings" className="nav-link" onClick={() => setMenuOpen(false)}><WorkspaceIcon name="users" /> Team bookings</NavLink>
                  <NavLink to="/manager/approvals" className="nav-link" onClick={() => setMenuOpen(false)}><WorkspaceIcon name="approved" /> Booking approvals</NavLink>
                </>
              )}
              {canAccess(user, 'Employee') && (
                <>
                  <NavLink to="/availability" className="nav-link" onClick={() => setMenuOpen(false)}><WorkspaceIcon name="search" /> Find a workspace</NavLink>
                  <NavLink to="/bookings" className="nav-link" onClick={() => setMenuOpen(false)}><WorkspaceIcon name="booking" /> My bookings</NavLink>
                  <NavLink to="/calendar" className="nav-link" onClick={() => setMenuOpen(false)}><WorkspaceIcon name="calendar" /> Booking calendar</NavLink>
                </>
              )}
            </>}
            <div className={useDashboardTheme ? "wbp-dashboard-logout mt-auto pt-3" : "mt-auto pt-3"}>
              <button className="btn nav-link w-100 text-start" type="button" disabled={signingOut}
                onClick={() => { void logout() }}>
                <WorkspaceIcon name="logout" />
                {signingOut ? 'Logging out…' : 'Log out'}
              </button>
              <p className="wbp-icon-credit mb-0">Icon credits goes to <a href="https://www.flaticon.com/uicons">Flaticon</a></p>
            </div>
          </nav>
        </aside>
        <main id="workspace-content" tabIndex={-1} className="wbp-content px-3 px-md-4 py-4 py-lg-5">
          {logoutError && <ErrorState message={logoutError} />}
          <Outlet />
        </main>
      </div>
      {!isAdmin && <Link to="/notifications" className="wbp-notification-bell"
        aria-label={unreadCount > 0 ? `Notifications, ${unreadCount} unread` : 'Notifications'}
        onClick={() => setMenuOpen(false)}>
        <WorkspaceIcon name="notifications" />
        {unreadCount > 0 && <span className="wbp-notification-count" aria-hidden="true">{unreadCount}</span>}
      </Link>}
    </div>
  )
}
