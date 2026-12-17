import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { BookingList } from '../components/BookingUi'
import { DashboardSummaryCard } from '../components/DashboardSummaryCard'
import { ErrorState, LoadingState } from '../components/States'
import { useAuth } from '../hooks/useAuth'
import { errorMessage } from '../services/apiClient'
import { getUpcomingBookings } from '../services/bookingApi'

export function EmployeeDashboardPage() {
  const auth = useAuth()
  const isManager = auth.status === 'authenticated' && auth.user.roles.includes('Manager')
  const upcoming = useQuery({
    queryKey: ['bookings', 'overview'],
    queryFn: ({ signal }) => getUpcomingBookings(signal),
  })
  const bookings = upcoming.data

  return (
    <div className="wbp-dashboard">
      <header className="mb-4">
        <h1 className="mb-0">{isManager ? 'Manager Dashboard' : 'Employee Dashboard'}</h1>
      </header>
      {upcoming.isPending && <LoadingState message="Loading your bookings..." />}
      {upcoming.isError && <ErrorState message={errorMessage(upcoming.error)} retry={() => { void upcoming.refetch() }} />}
      {bookings && (
        <>
          <dl className="wbp-dashboard-grid mb-4">
            <DashboardSummaryCard label="Upcoming bookings" icon="calendar" count={bookings.length} />
            <DashboardSummaryCard label="Pending approvals" icon="clock" count={bookings.filter(booking => booking.status === 1).length} />
          </dl>
          <section className="wbp-panel p-3 p-md-4" aria-labelledby="upcoming-bookings-heading">
            <h2 className="h5 fw-semibold" id="upcoming-bookings-heading">Upcoming bookings</h2>
            {bookings.length ? (
              <>
                <BookingList bookings={bookings.slice(0, 5)} dateOnly />
                {bookings.length > 5 && <Link to="/bookings">View all bookings</Link>}
              </>
            ) : <p className="wbp-dashboard-muted mb-0">No upcoming bookings.</p>}
          </section>
        </>
      )}
    </div>
  )
}
