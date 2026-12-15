import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link, NavLink } from 'react-router'
import { BookingList, PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getBookings } from '../services/bookingApi'
import { CalendarPage } from './CalendarPage'

export function BookingsPage({ view = 'upcoming' }: { view?: 'upcoming' | 'calendar' }) {
  const calendar = view === 'calendar'
  const [page, setPage] = useState(1)
  const result = useQuery({
    queryKey: ['bookings', 'list', page],
    queryFn: ({ signal }) => getBookings({ page }, signal),
    enabled: !calendar,
  })

  return (
    <>
      <PageHeading title="My bookings">
        <Link className="btn btn-primary" to="/availability"><WorkspaceIcon name="search" /> Find a workspace</Link>
      </PageHeading>
      <nav className="nav nav-pills gap-2 mb-3" aria-label="Booking views">
        <NavLink end to="/bookings" className="nav-link">Ongoing and upcoming</NavLink>
        <NavLink to="/bookings/calendar" className="nav-link"><WorkspaceIcon name="calendar" /> View in calendar</NavLink>
      </nav>
      {calendar && <CalendarPage />}
      {!calendar && result.isPending && <LoadingState message="Loading bookings..." />}
      {!calendar && result.isError && <ErrorState message={errorMessage(result.error)} retry={() => { void result.refetch() }} />}
      {!calendar && result.data && (
        <>
          {result.data.items.length ? <section className="wbp-panel px-3 px-md-4"><BookingList bookings={result.data.items} /></section>
            : <EmptyState title="No upcoming bookings" />}
          <Pagination result={result.data} changePage={setPage} label="Booking pages" />
        </>
      )}
    </>
  )
}
