import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, NavLink } from 'react-router'
import { BookingList, PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getBookings } from '../services/bookingApi'
import { bookingStatuses } from '../types/bookings'
import type { BookingStatus } from '../types/bookings'

export function BookingsPage({ history = false }: { history?: boolean }) {
  const [page, setPage] = useState(1)
  const [status, setStatus] = useState<BookingStatus>()
  const result = useQuery({
    queryKey: ['bookings', 'list', history, page, status],
    queryFn: ({ signal }) => getBookings({ history, page, status }, signal),
  })

  return (
    <>
      <PageHeading title={history ? 'Booking history' : 'My bookings'}>
        <Link className="btn btn-primary" to="/availability"><WorkspaceIcon name="search" /> Find a workspace</Link>
      </PageHeading>
      <nav className="nav nav-pills gap-2 mb-3" aria-label="Booking views">
        <NavLink end to="/bookings" className="nav-link">Ongoing and upcoming</NavLink>
        <NavLink to="/bookings/history" className="nav-link"><WorkspaceIcon name="history" /> History</NavLink>
      </nav>
      {history && (
        <div className="mb-3 wbp-input-width">
          <label className="form-label" htmlFor="history-status">Status</label>
          <select id="history-status" className="form-select" value={status ?? ''}
            onChange={event => {
              setStatus(event.target.value ? Number(event.target.value) as BookingStatus : undefined)
              setPage(1)
            }}>
            <option value="">All statuses</option>
            {Object.entries(bookingStatuses).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
          </select>
        </div>
      )}
      {result.isPending && <LoadingState message="Loading bookings..." />}
      {result.isError && <ErrorState message={errorMessage(result.error)} retry={() => { void result.refetch() }} />}
      {result.data && (
        <>
          {result.data.items.length ? <section className="wbp-panel px-3 px-md-4"><BookingList bookings={result.data.items} /></section>
            : <EmptyState title={history ? 'No matching history' : 'No upcoming bookings'} />}
          <Pagination result={result.data} changePage={setPage} label="Booking pages" />
        </>
      )}
    </>
  )
}
