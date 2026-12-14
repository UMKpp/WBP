import { Link, Outlet, useMatch } from 'react-router'
import { useAuth } from '../hooks/useAuth'

export function Brand({ compact = false }: { compact?: boolean }) {
  return (
    <Link className="wbp-brand d-inline-flex align-items-center gap-2 text-decoration-none" to="/" aria-label="Workspace Booking home">
      <span className="wbp-mark" aria-hidden="true">{compact ? 'WBP' : 'W'}</span>
      {!compact && <span>Workspace Booking</span>}
    </Link>
  )
}

export function PublicLayout() {
  const auth = useAuth()
  const isHomePage = useMatch('/')
  const isLoginPage = useMatch('/login')
  const isRegistrationPage = useMatch('/register')
  const backgroundClass = isHomePage ? 'wbp-public-home'
    : isLoginPage ? 'wbp-public-login'
    : isRegistrationPage ? 'wbp-public-register'
    : ''
  return (
    <div className={`wbp-public-layout ${backgroundClass}`}>
      <header className={backgroundClass ? 'wbp-public-header' : 'wbp-header border-bottom bg-white'}>
        <div className="container d-flex flex-wrap align-items-center justify-content-between gap-2 py-3">
          <Brand compact />
          <nav className="d-flex flex-wrap gap-2" aria-label="Public navigation">
            {auth.status === 'authenticated' ? (
              <Link className="btn btn-sm btn-outline-primary" to="/dashboard">Dashboard</Link>
            ) : (
              <>
                <Link className="btn btn-outline-primary" to="/login">Sign in</Link>
                <Link className="btn btn-primary" to="/register">Register</Link>
              </>
            )}
          </nav>
        </div>
      </header>
      <div className="wbp-public-content">
        <Outlet />
      </div>
    </div>
  )
}
