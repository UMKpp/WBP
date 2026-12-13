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
            <p className="lead text-body-secondary mb-4">Find desks and meeting rooms, and manage your reservations in one place.</p>
            {auth.status === 'authenticated' ? (
              <Link to="/dashboard" className="btn btn-primary">Open dashboard</Link>
            ) : (
              <div className="d-flex flex-wrap gap-2">
                <Link to="/login" className="btn btn-primary">Sign in to your workspace</Link>
                <Link to="/register" className="btn btn-outline-secondary">Create an account</Link>
              </div>
            )}
          </div>
          <div className="col-lg-5">
            <div className="wbp-home-summary rounded-3 p-4">
              <h2 className="h5 mb-3">Your workspace</h2>
              <ul className="list-unstyled mb-0 text-body-secondary">
                <li className="py-2 border-bottom">Meeting rooms and hot desks</li>
                <li className="py-2">Team booking and workspace administration</li>
              </ul>
            </div>
          </div>
        </div>
      </section>
    </main>
  )
}
