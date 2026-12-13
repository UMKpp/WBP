import { Link, Outlet } from 'react-router'
import { useAuth } from '../hooks/useAuth'

export function Brand() {
  return (
    <Link className="wbp-brand d-inline-flex align-items-center gap-2 text-decoration-none" to="/" aria-label="Workspace Booking home">
      <span className="wbp-mark" aria-hidden="true">W</span>
      <span>Workspace Booking</span>
    </Link>
  )
}

export function PublicLayout() {
  const auth = useAuth()
  return (
    <>
      <header className="wbp-header border-bottom bg-white">
        <div className="container d-flex flex-wrap align-items-center justify-content-between gap-2 py-3">
          <Brand />
          <nav className="d-flex flex-wrap gap-1" aria-label="Public navigation">
            {auth.status === 'authenticated' ? (
              <Link className="btn btn-sm btn-outline-primary" to="/dashboard">Dashboard</Link>
            ) : (
              <>
                <Link className="btn btn-sm btn-link" to="/login">Sign in</Link>
                <Link className="btn btn-sm btn-outline-primary" to="/register">Register</Link>
              </>
            )}
          </nav>
        </div>
      </header>
      <Outlet />
    </>
  )
}
