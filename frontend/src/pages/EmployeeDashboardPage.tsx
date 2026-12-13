import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { BookingList, PageHeading } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getBookings } from '../services/bookingApi'

export function EmployeeDashboardPage() {
  const upcoming = useQuery({
    queryKey: ['bookings', 'overview'],
    queryFn: ({ signal }) => getBookings({ pageSize: 5 }, signal),
  })

  return (
    <>
      <PageHeading title="Employee dashboard" localTimes />
      <nav className="d-flex flex-wrap gap-2 mb-4" aria-label="Employee shortcuts">
        <Link className="btn btn-primary" to="/availability">Find a workspace</Link>
        <Link className="btn btn-outline-secondary" to="/bookings">My bookings</Link>
        <Link className="btn btn-outline-secondary" to="/calendar">Booking calendar</Link>
      </nav>
      {upcoming.isPending && <LoadingState message="Loading your bookings..." />}
      {upcoming.isError && <ErrorState message={errorMessage(upcoming.error)} retry={() => { void upcoming.refetch() }} />}
      {upcoming.data && (
        <>
          <p className="mb-3"><strong>{upcoming.data.totalCount}</strong> ongoing or upcoming bookings</p>
          {upcoming.data.items.length ? (
            <section className="wbp-panel p-3 p-md-4">
              <h2 className="h5">Ongoing and upcoming</h2>
              <BookingList bookings={upcoming.data.items} />
              {upcoming.data.totalCount > upcoming.data.items.length && <Link to="/bookings">View all bookings</Link>}
            </section>
          ) : <EmptyState title="No upcoming bookings">Find an available room or desk to make a reservation.</EmptyState>}
        </>
      )}
    </>
  )
}
