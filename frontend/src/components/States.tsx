import type { ReactNode } from 'react'
import { useEffect, useState } from 'react'

export function BookingSuccessAlert({ message }: { message: string }) {
  const [visible, setVisible] = useState(true)

  useEffect(() => {
    const timer = window.setTimeout(() => setVisible(false), 1000)
    return () => window.clearTimeout(timer)
  }, [])

  return visible ? <p className="alert alert-success" role="status">{message}</p> : null
}

export function LoadingState({ message = 'Loading…' }: { message?: string }) {
  return (
    <p className="d-flex align-items-center justify-content-center gap-2 py-5 text-body-secondary" role="status">
      <span className="spinner-border spinner-border-sm" aria-hidden="true" />
      {message}
    </p>
  )
}

export function ErrorState({ message, retry }: { message: string; retry?: () => void }) {
  return (
    <div className="alert alert-danger text-break" role="alert">
      {message}
      {retry && <button type="button" className="btn btn-sm btn-outline-danger ms-3" onClick={retry}>Try again</button>}
    </div>
  )
}

export function EmptyState({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <section className="wbp-panel p-4">
      <h2 className="h5">{title}</h2>
      <div className="text-body-secondary">{children}</div>
    </section>
  )
}
