import { Link, Outlet, useMatch } from 'react-router'
import { dashboardPath } from '../auth/roles'
import { useAuth } from '../hooks/useAuth'

export function Brand() {
  const auth = useAuth()
  const isAuthenticated = auth.status === 'authenticated'
  return (
    <Link className="d-inline-flex text-decoration-none" to={isAuthenticated ? dashboardPath(auth.user) : '/'}
      aria-label={isAuthenticated ? 'WBP dashboard' : 'WBP home'}>
      <span className="wbp-mark" aria-hidden="true">WBP</span>
    </Link>
  )
}

export function PublicLayout() {
  const auth = useAuth()
  const isHomePage = useMatch('/')
  const isLoginPage = useMatch('/login')
  const isRegistrationPage = useMatch('/register')
  let backgroundClass = ''
  if (isHomePage) backgroundClass = 'wbp-public-home'
  else if (isLoginPage) backgroundClass = 'wbp-public-login'
  else if (isRegistrationPage) backgroundClass = 'wbp-public-register'
  return (
    <div className={`wbp-public-layout ${backgroundClass}`}>
      <header className={backgroundClass ? 'wbp-public-header' : 'wbp-header border-bottom bg-white'}>
        <div className="container d-flex flex-wrap align-items-center justify-content-between gap-2 py-3">
          <Brand />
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
