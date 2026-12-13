import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { formatDateTime, localTimeZone } from '../services/bookingDates'
import { bookingStatuses } from '../types/bookings'
import type { Booking, BookingStatus, Page } from '../types/bookings'

const statusClasses: Record<BookingStatus, string> = {
  1: 'text-warning-emphasis bg-warning-subtle',
  2: 'text-success-emphasis bg-success-subtle',
  3: 'text-danger-emphasis bg-danger-subtle',
  4: 'text-secondary-emphasis bg-secondary-subtle',
  5: 'text-primary-emphasis bg-primary-subtle',
}

export function StatusBadge({ status }: { status: BookingStatus }) {
  return <span className={`badge rounded-pill ${statusClasses[status]}`}>{bookingStatuses[status]}</span>
}

export function PageHeading({ title, children, localTimes = false }: {
  title: string
  children?: ReactNode
  localTimes?: boolean
}) {
  return (
    <header className="d-flex flex-wrap align-items-start justify-content-between gap-2 mb-4">
      <div>
        <h1 className="h2 mb-1">{title}</h1>
        {localTimes && <p className="text-body-secondary mb-0">Local time ({localTimeZone})</p>}
      </div>
      {children}
    </header>
  )
}

export function BookingList({ bookings }: { bookings: Booking[] }) {
  return (
    <ul className="list-group list-group-flush">
      {bookings.map(booking => (
        <li key={booking.id} className="list-group-item bg-transparent px-0 py-3">
          <div className="d-flex flex-wrap align-items-start justify-content-between gap-2">
            <div className="text-break">
              <Link className="fw-semibold" to={`/bookings/${booking.id}`}>{booking.resourceName}</Link>
              <div className="small text-body-secondary">
                {formatDateTime(booking.startTimeUtc)} to {formatDateTime(booking.endTimeUtc)}
              </div>
            </div>
            <StatusBadge status={booking.status} />
          </div>
        </li>
      ))}
    </ul>
  )
}

export function Pagination({ result, changePage, label = 'Pagination' }: {
  result: Page<unknown>
  changePage: (page: number) => void
  label?: string
}) {
  const pageCount = Math.ceil(result.totalCount / result.pageSize)
  if (result.page === 1 && pageCount <= 1) return null
  return (
    <nav className="d-flex flex-wrap align-items-center gap-2 mt-3" aria-label={label}>
      <button className="btn btn-sm btn-outline-secondary" type="button" disabled={result.page <= 1}
        onClick={() => changePage(result.page - 1)}>Previous</button>
      <span className="small text-body-secondary">Page {result.page} of {Math.max(1, pageCount)}</span>
      <button className="btn btn-sm btn-outline-secondary" type="button" disabled={result.page >= pageCount}
        onClick={() => changePage(result.page + 1)}>Next</button>
    </nav>
  )
}
