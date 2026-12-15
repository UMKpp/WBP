import { useQuery } from '@tanstack/react-query'
import { WorkspaceIcon } from './WorkspaceIcon'
import type { ReactNode } from 'react'
import { Link } from 'react-router'
import { formatDate, formatDateTime, formatTime } from '../services/bookingDates'
import { getResource } from '../services/bookingApi'
import { bookingStatuses } from '../types/bookings'
import type { Booking, BookingStatus, Page, ResourceType } from '../types/bookings'

const statusClasses: Record<BookingStatus, string> = {
  1: 'text-warning-emphasis bg-warning-subtle',
  2: 'text-success-emphasis bg-success-subtle',
  3: 'text-danger-emphasis bg-danger-subtle',
  4: 'text-secondary-emphasis bg-secondary-subtle',
  5: 'text-primary-emphasis bg-primary-subtle',
}

interface BookingStatusProps {
  status: BookingStatus
  resourceId?: string
  resourceType?: ResourceType
}

export function BookingStatusLabel({ status, resourceId, resourceType }: BookingStatusProps) {
  const resource = useQuery({
    queryKey: ['catalog', 'resource', resourceId],
    queryFn: ({ signal }) => getResource(resourceId!, signal),
    enabled: status === 2 && resourceType === undefined && !!resourceId,
    staleTime: 60_000,
  })
  return status === 2 && (resourceType ?? resource.data?.type) === 2 ? 'Booked' : bookingStatuses[status]
}

export function StatusBadge(props: BookingStatusProps) {
  return <span className={`badge rounded-pill ${statusClasses[props.status]}`}><BookingStatusLabel {...props} /></span>
}

export function PageHeading({ title, children }: {
  title: string
  children?: ReactNode
}) {
  return (
    <header className="d-flex flex-wrap align-items-start justify-content-between gap-2 mb-4">
      <div>
        <h1 className="h2 mb-1">{title}</h1>
      </div>
      {children}
    </header>
  )
}

function formatBookingRange(startTimeUtc: string, endTimeUtc: string) {
  const isSameDay = formatDate(startTimeUtc) === formatDate(endTimeUtc)
  const end = isSameDay ? formatTime(endTimeUtc) : formatDateTime(endTimeUtc)
  return `${formatDateTime(startTimeUtc)} to ${end}`
}

export function BookingList({ bookings, dateOnly = false }: { bookings: Booking[]; dateOnly?: boolean }) {
  return (
    <ul className="list-group list-group-flush">
      {bookings.map(booking => (
        <li key={booking.id} className="list-group-item bg-transparent px-0 py-3">
          <div className="d-flex flex-wrap align-items-start justify-content-between gap-2">
            <div className="text-break">
              <Link className="fw-semibold" to={`/bookings/${booking.id}`}>{booking.resourceName}</Link>
              <div className="small text-body-secondary">
                {dateOnly ? formatDate(booking.startTimeUtc) : formatBookingRange(booking.startTimeUtc, booking.endTimeUtc)}
              </div>
            </div>
            <StatusBadge status={booking.status} resourceId={booking.resourceId} />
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
        onClick={() => changePage(result.page - 1)}><WorkspaceIcon name="previous" /> Previous</button>
      <span className="small text-body-secondary">Page {result.page} of {Math.max(1, pageCount)}</span>
      <button className="btn btn-sm btn-outline-secondary" type="button" disabled={result.page >= pageCount}
        onClick={() => changePage(result.page + 1)}><WorkspaceIcon name="next" /> Next</button>
    </nav>
  )
}
