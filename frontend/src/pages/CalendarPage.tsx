import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { PageHeading, StatusBadge } from '../components/BookingUi'
import { ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getCalendarBookings } from '../services/bookingApi'
import { formatTime, localDateTimeInput } from '../services/bookingDates'
import type { Booking } from '../types/bookings'

const weekdays = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']
const monthFormat = new Intl.DateTimeFormat(undefined, { month: 'long' })
const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'full' })
const months = Array.from({ length: 12 }, (_, month) => monthFormat.format(new Date(2000, month, 1)))

function localDate(date: Date) {
  return localDateTimeInput(date).slice(0, 10)
}

function CalendarBooking({ booking }: { booking: Booking }) {
  return <Link to={`/bookings/${booking.id}`} className="wbp-calendar-booking rounded text-reset text-decoration-none" data-status={booking.status}>
    <span className="fw-semibold">{booking.resourceName}</span>
    <span className="small text-body-secondary">{formatTime(booking.startTimeUtc)} - {formatTime(booking.endTimeUtc)}</span>
    <StatusBadge status={booking.status} resourceId={booking.resourceId} />
  </Link>
}

export function CalendarPage() {
  const today = localDate(new Date())
  const [selectedDate, setSelectedDate] = useState(today)
  const bookings = useQuery({ queryKey: ['bookings', 'calendar'], queryFn: ({ signal }) => getCalendarBookings(signal) })
  const [year, monthNumber, selectedDay] = selectedDate.split('-').map(Number)
  const month = monthNumber - 1
  const firstWeekday = new Date(year, month, 1).getDay()
  const daysInMonth = new Date(year, month + 1, 0).getDate()
  const cellCount = Math.ceil((firstWeekday + daysInMonth) / 7) * 7
  const bookingTimes = bookings.data?.map(booking => ({
    booking, start: Date.parse(booking.startTimeUtc), end: Date.parse(booking.endTimeUtc),
  })) ?? []
  const days = Array.from({ length: daysInMonth }, (_, index) => {
    const number = index + 1
    const start = new Date(year, month, number)
    const end = new Date(year, month, number + 1)
    return {
      number, date: localDate(start), label: dateFormat.format(start),
      bookings: bookingTimes.filter(booking => booking.start < end.getTime() && booking.end > start.getTime())
        .map(interval => interval.booking),
    }
  })
  const selected = days[selectedDay - 1]

  function selectMonth(nextYear: number, nextMonth: number) {
    const lastDay = new Date(nextYear, nextMonth + 1, 0).getDate()
    setSelectedDate(localDate(new Date(nextYear, nextMonth, Math.min(selectedDay, lastDay))))
  }

  return <section className="wbp-calendar-page">
    <PageHeading title="Booking calendar" />
    <div className="wbp-calendar-selectors d-flex flex-wrap gap-2 mb-4">
      <label className="form-label">Year
        <input key={year} className="form-control" type="number" min={1000} max={9999} defaultValue={year}
          onBlur={event => {
            const nextYear = event.currentTarget.valueAsNumber
            if (Number.isInteger(nextYear) && event.currentTarget.validity.valid) selectMonth(nextYear, month)
            else event.currentTarget.value = String(year)
          }} onKeyDown={event => { if (event.key === 'Enter') event.currentTarget.blur() }} />
      </label>
      <label className="form-label">Month
        <select className="form-select" value={month} onChange={event => selectMonth(year, Number(event.target.value))}>
          {months.map((name, index) => <option value={index} key={name}>{name}</option>)}
        </select>
      </label>
      <label className="form-label">Date
        <input className="form-control" type="date" min="1000-01-01" max="9999-12-31" value={selectedDate}
          onChange={event => {
            if (event.currentTarget.value && event.currentTarget.validity.valid) setSelectedDate(event.currentTarget.value)
          }} />
      </label>
    </div>
    {bookings.isPending && <LoadingState message="Loading bookings..." />}
    {bookings.isError && <ErrorState message={errorMessage(bookings.error)} retry={() => { void bookings.refetch() }} />}
    <h2 className="mb-3" id="booking-calendar-month">{months[month]} {year}</h2>
    <div className="wbp-calendar-grid" role="group" aria-labelledby="booking-calendar-month">
      {weekdays.map(day => <div className="wbp-calendar-weekday text-center fw-semibold" key={day}>
        <span className="d-none d-xl-inline">{day}</span>
        <abbr className="d-xl-none text-decoration-none" title={day}>{day.slice(0, 3)}</abbr>
      </div>)}
      {Array.from({ length: cellCount }, (_, index) => {
        const day = days[index - firstWeekday]
        if (!day) return <div className="wbp-calendar-day" aria-hidden="true" key={`blank-${index}`} />
        const isToday = day.date === today
        const isSelected = day.date === selectedDate
        return <div className="wbp-calendar-day" key={day.date} data-today={isToday} data-selected={isSelected}>
          <button className="btn wbp-calendar-date" type="button" aria-current={isToday ? 'date' : undefined}
            aria-pressed={isSelected} aria-label={`${day.label}, ${day.bookings.length} bookings`}
            onClick={() => setSelectedDate(day.date)}>
            {day.number}
            {day.bookings.length > 0 && <span className="wbp-calendar-count d-md-none" aria-hidden="true">{day.bookings.length}</span>}
          </button>
          <div className="d-none d-md-grid gap-1">
            {day.bookings.map(booking => <CalendarBooking booking={booking} key={booking.id} />)}
          </div>
        </div>
      })}
    </div>
    <section className="wbp-panel d-md-none mt-3 p-3" aria-label="Selected date bookings">
      <h2>{selected.label}</h2>
      {selected.bookings.length > 0 ? <div className="d-grid gap-2">
        {selected.bookings.map(booking => <CalendarBooking booking={booking} key={booking.id} />)}
      </div> : bookings.isSuccess && <p className="mb-0">No bookings on this date.</p>}
    </section>
  </section>
}
