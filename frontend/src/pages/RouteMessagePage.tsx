import { Link } from 'react-router'

export function ForbiddenPage() {
  return (
    <section className="wbp-panel p-4">
      <h1 className="h2">Access denied</h1>
      <p className="text-body-secondary">Your role has no permission to open this page.</p>
      <Link className="btn btn-primary" to="/dashboard">Back to dashboard</Link>
    </section>
  )
}

export function NotFoundPage() {
  return (
    <main className="container py-5">
      <h1 className="h2">Page not found</h1>
      <Link to="/" className="btn btn-primary">Back to home</Link>
    </main>
  )
}
