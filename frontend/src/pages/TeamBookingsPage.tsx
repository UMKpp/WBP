import { useQuery } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router'
import { PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { TeamBookingList, teamBookingEmptyHint } from '../components/TeamBookingList'
import { errorMessage } from '../services/apiClient'
import { getTeamBookings } from '../services/managerApi'
import { bookingStatuses } from '../types/bookings'
import type { BookingStatus } from '../types/bookings'

export function TeamBookingsPage() {
  const [params, setParams] = useSearchParams()
  const pageNumber = Number(params.get('page'))
  const page = Number.isInteger(pageNumber) && pageNumber >= 1 && pageNumber <= 21474836 ? pageNumber : 1
  const statusValue = Number(params.get('status'))
  const status = Object.hasOwn(bookingStatuses, statusValue) ? statusValue as BookingStatus : undefined
  const team = useQuery({
    queryKey: ['team-bookings', 'list', page, status],
    queryFn: ({ signal }) => getTeamBookings(page, status, signal),
  })

  function changePage(next: number) {
    const updated = new URLSearchParams(params)
    updated.set('page', String(next))
    setParams(updated)
  }

  return (
    <>
      <PageHeading title="Team bookings" localTimes>
        <Link to="/manager/approvals" className="btn btn-outline-primary">Review approvals</Link>
      </PageHeading>
      <div className="mb-3 wbp-input-width">
        <label className="form-label" htmlFor="team-booking-status">Status</label>
        <select id="team-booking-status" className="form-select" value={status ?? ''} onChange={event => {
          setParams(event.target.value ? { status: event.target.value } : {})
        }}>
          <option value="">All statuses</option>
          {Object.entries(bookingStatuses).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
        </select>
      </div>
      {team.isPending && <LoadingState message="Loading team bookings..." />}
      {team.isError && <ErrorState message={errorMessage(team.error)} retry={() => { void team.refetch() }} />}
      {team.data && (
        <>
          {team.data.items.length
            ? <section className="wbp-panel px-3 px-md-4"><TeamBookingList items={team.data.items} /></section>
            : <EmptyState title="No matching team bookings">{status ? 'Try another status filter.' : teamBookingEmptyHint}</EmptyState>}
          <Pagination result={team.data} changePage={changePage} label="Team booking pages" />
        </>
      )}
    </>
  )
}
