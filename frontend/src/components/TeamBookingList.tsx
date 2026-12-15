import type { ReactNode } from 'react'
import { StatusBadge } from './BookingUi'
import { formatDate, formatDateTime } from '../services/bookingDates'
import type { TeamBooking } from '../services/managerApi'

export function TeamBookingList({ items, actions, dateOnly = false }: {
  items: TeamBooking[]
  actions?: (item: TeamBooking) => ReactNode
  dateOnly?: boolean
}) {
  return (
    <ul className="list-group list-group-flush">
      {items.map(item => (
        <li key={item.booking.id} className="list-group-item bg-transparent px-0 py-3">
          <div className="d-flex flex-wrap align-items-start justify-content-between gap-2">
            <div className="text-break">
              <div className="fw-semibold">{item.booking.resourceName}</div>
              {!dateOnly && <div>{item.fullName}</div>}
              <div className="small text-body-secondary">
                {dateOnly ? formatDate(item.booking.startTimeUtc) : `${formatDateTime(item.booking.startTimeUtc)} to ${formatDateTime(item.booking.endTimeUtc)}`}
              </div>
            </div>
            <StatusBadge status={item.booking.status} resourceId={item.booking.resourceId} />
          </div>
          {actions?.(item)}
        </li>
      ))}
    </ul>
  )
}

export const teamBookingEmptyHint = 'If you expect to see bookings, ask an administrator to check your team assignment.'
