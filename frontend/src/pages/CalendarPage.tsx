import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { BookingList, PageHeading } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getCalendarBookings } from '../services/bookingApi'
import { localDateTimeInput, nextLocalDate } from '../services/bookingDates'

export function CalendarPage() {
  const [date, setDate] = useState(() => localDateTimeInput(new Date()).slice(0, 10))
  const bookings = useQuery({ queryKey: ['bookings', 'calendar'], queryFn: ({ signal }) => getCalendarBookings(signal) })
  const start = Date.parse(`${date}T00:00`)
  const end = Date.parse(`${nextLocalDate(date, 1)}T00:00`)
  const dayBookings = bookings.data?.filter(booking =>
    Date.parse(booking.startTimeUtc) < end && Date.parse(booking.endTimeUtc) > start)

  return (
    <>
      <PageHeading title="Booking calendar" localTimes />
      <div className="d-flex flex-wrap align-items-end gap-2 mb-4">
        <button className="btn btn-outline-secondary" type="button" onClick={() => setDate(nextLocalDate(date, -1))}>Previous day</button>
        <div className="wbp-input-width">
          <label className="form-label" htmlFor="calendar-date">Date</label>
          <input id="calendar-date" className="form-control" type="date" value={date}
            onChange={event => { if (event.target.value) setDate(event.target.value) }} />
        </div>
        <button className="btn btn-outline-secondary" type="button" onClick={() => setDate(nextLocalDate(date, 1))}>Next day</button>
      </div>
      {bookings.isPending && <LoadingState message="Loading calendar..." />}
      {bookings.isError && <ErrorState message={errorMessage(bookings.error)} retry={() => { void bookings.refetch() }} />}
      {dayBookings && (dayBookings.length ? (
        <section className="wbp-panel p-3 p-md-4"><h2 className="h5">Bookings on this date</h2><BookingList bookings={dayBookings} /></section>
      ) : <EmptyState title="No bookings on this date">Choose another day to see your bookings.</EmptyState>)}
    </>
  )
}
