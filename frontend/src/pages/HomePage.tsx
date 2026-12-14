import { Link } from 'react-router'
import { useAuth } from '../hooks/useAuth'

export function HomePage() {
  const auth = useAuth()
  return (
    <main className="container py-5">
      <section className="wbp-panel p-4 p-md-5 my-lg-4">
        <div className="row align-items-center gy-4">
          <div className="col-lg-7">
            <h1 className="display-5 fw-semibold mb-3">Workspace Booking Platform</h1>
            <p className="lead mb-4">Find and book meeting rooms and hot desks, manage your reservations, and keep your workspace organised in one place.</p>
            {auth.status === 'authenticated' ? (
              <Link to="/dashboard" className="btn btn-primary">Open dashboard</Link>
            ) : (
              <div className="d-flex flex-wrap gap-2">
                <Link to="/login" className="btn btn-primary">Sign in to WBP</Link>
                <Link to="/register" className="btn btn-light border">Create new account</Link>
              </div>
            )}
          </div>
          <div className="col-lg-5">
            <div className="wbp-home-summary rounded-3 p-4">
              <h2 className="h5 mb-3">Your workspace</h2>
              <ul className="list-unstyled mb-0">
                <li className="py-2 border-bottom">Meeting room and hot desk bookings</li>
                <li className="py-2">Team bookings and workspace management</li>
              </ul>
            </div>
          </div>
        </div>
      </section>
    </main>
  )
}
