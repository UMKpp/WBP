const dateTimeFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })
const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' })
const timeFormat = new Intl.DateTimeFormat(undefined, { hour: 'numeric', minute: '2-digit' })

export const millisecondsPerMinute = 60_000
export const millisecondsPerDay = 24 * 60 * millisecondsPerMinute
export const lastSupportedBookingTime = new Date(9999, 11, 31, 23, 59).getTime()

export function nextBookingMinute(now: number) {
  return Math.ceil(now / millisecondsPerMinute) * millisecondsPerMinute
}

export function latestBookingStart(now: number, maximumDaysAhead: number, occurrenceCount = 1) {
  const recurrenceOffset = (occurrenceCount - 1) * 7 * millisecondsPerDay
  return Math.min(now + maximumDaysAhead * millisecondsPerDay, lastSupportedBookingTime) - recurrenceOffset
}

export const formatDate = (value: string) => dateFormat.format(new Date(value))
export const formatDateTime = (value: string) => dateTimeFormat.format(new Date(value))
export const formatTime = (value: string) => timeFormat.format(new Date(value))

export function localDateTimeInput(date: Date) {
  if (!Number.isFinite(date.getTime())) return ''
  const pad = (value: number) => String(value).padStart(2, '0')
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`
}

export function parseLocalDateTime(value: string) {
  const date = new Date(value)
  // A nonexistent wall-clock time during a daylight-saving change is invalid.
  return Number.isFinite(date.getTime()) && localDateTimeInput(date) === value ? date : null
}

export function nextLocalDate(date: string, direction: number) {
  const day = new Date(`${date}T12:00`)
  day.setDate(day.getDate() + direction)
  return localDateTimeInput(day).slice(0, 10)
}

export function canChangeBooking(booking: { startTimeUtc: string; status: number }) {
  return (booking.status === 1 || booking.status === 2) && Date.parse(booking.startTimeUtc) > Date.now()
}
