import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useForm, useWatch } from 'react-hook-form'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router'
import { z } from 'zod'
import { validateForm } from '../components/AuthForm'
import { PageHeading, StatusBadge } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { invalidateBookingViews } from '../hooks/bookingQueries'
import { useBookingLimits } from '../hooks/useBookingLimits'
import { errorMessage } from '../services/apiClient'
import { createBooking, createRecurring, getBooking, getCatalog, getResource, updateBooking } from '../services/bookingApi'
import {
  canChangeBooking, lastSupportedBookingTime, latestBookingStart, localDateTimeInput, millisecondsPerDay,
  millisecondsPerMinute, nextBookingMinute, parseLocalDateTime,
} from '../services/bookingDates'
import type { Booking, RecurringBookingResult, Resource, SaveBooking } from '../types/bookings'

const formSchema = z.object({
  resourceId: z.string().min(1, 'Choose a workspace.'),
  start: z.string().refine(value => !!parseLocalDateTime(value), 'Choose a valid local start time.'),
  end: z.string().refine(value => !!parseLocalDateTime(value), 'Choose a valid local end time.'),
  frequency: z.enum(['once', 'weekly']),
  occurrenceCount: z.enum(['2', '3', '4']),
}).refine(({ start, end }) => new Date(end) > new Date(start), {
  path: ['end'], message: 'End time must be after start time.',
})

const occurrenceDateFormat = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric' })
const occurrenceTimeFormat = new Intl.DateTimeFormat('en-US', { hour: 'numeric', minute: '2-digit', hour12: true })

function formatOccurrence(startTimeUtc: string, endTimeUtc: string) {
  const start = new Date(startTimeUtc)
  const end = new Date(endTimeUtc)
  const isSameDate = start.toDateString() === end.toDateString()
  const time = isSameDate
    ? occurrenceTimeFormat.formatRange(start, end).replace(/[–—]/g, '-')
    : `${occurrenceTimeFormat.format(start)} - ${occurrenceTimeFormat.format(end)}`

  return {
    date: occurrenceDateFormat.formatRange(start, end),
    time: time.replace(/:00(?=\D|$)/g, ''),
  }
}

type BookingFields = z.infer<typeof formSchema>

export function NewBookingPage() {
  const [params] = useSearchParams()
  const resourceId = params.get('resourceId') ?? ''
  const start = localDateTimeInput(new Date(params.get('start') ?? ''))
  const end = localDateTimeInput(new Date(params.get('end') ?? ''))
  const resource = useQuery({
    queryKey: ['catalog', 'resource', resourceId],
    queryFn: ({ signal }) => getResource(resourceId, signal),
    enabled: !!resourceId,
  })

  if (!resourceId) {
    return <EmptyState title="Select a workspace first"><Link to="/availability"><WorkspaceIcon name="search" /> Search availability</Link></EmptyState>
  }
  if (resource.isPending) return <LoadingState message="Loading workspace..." />
  if (resource.isError) {
    return <><ErrorState message={errorMessage(resource.error)} /><Link to="/availability">Back to availability</Link></>
  }
  return <BookingForm key={`${resourceId}-${start}-${end}`} resources={[resource.data]}
    initial={{ resourceId, start, end, frequency: 'once', occurrenceCount: '2' }} />
}

export function EditBookingPage() {
  const { bookingId = '' } = useParams()
  const booking = useQuery({
    queryKey: ['bookings', 'detail', bookingId],
    queryFn: ({ signal }) => getBooking(bookingId, signal),
  })
  const resources = useQuery({
    queryKey: ['catalog', 'active-resources'],
    queryFn: ({ signal }) => getCatalog<Resource>('resources?isActive=true', signal),
  })
  if (booking.isPending || resources.isPending) return <LoadingState message="Loading booking..." />
  if (booking.isError || resources.isError) {
    return <ErrorState message={errorMessage(booking.error ?? resources.error)}
      retry={() => { void booking.refetch(); void resources.refetch() }} />
  }
  if (!canChangeBooking(booking.data)) {
    return <EmptyState title="This booking cannot be edited"><Link to={`/bookings/${bookingId}`}>View booking</Link></EmptyState>
  }
  return <BookingForm key={bookingId} booking={booking.data} resources={resources.data}
    initial={{
      resourceId: booking.data.resourceId, start: localDateTimeInput(new Date(booking.data.startTimeUtc)),
      end: localDateTimeInput(new Date(booking.data.endTimeUtc)), frequency: 'once', occurrenceCount: '2',
    }} />
}

function BookingForm({ booking, resources, initial }: { booking?: Booking; resources: Resource[]; initial: BookingFields }) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()
  const [series, setSeries] = useState<RecurringBookingResult>()
  const { policy, now } = useBookingLimits()
  const { control, register, handleSubmit, setError, formState: { errors } } = useForm<BookingFields>({ defaultValues: initial })
  const [frequency, occurrenceCount, resourceId, startInput] = useWatch({
    control, name: ['frequency', 'occurrenceCount', 'resourceId', 'start'],
  })
  const save = useMutation({
    mutationFn: async (fields: BookingFields) => {
      const body: SaveBooking = {
        resourceId: fields.resourceId,
        startTimeUtc: new Date(fields.start).toISOString(),
        endTimeUtc: new Date(fields.end).toISOString(),
      }
      if (booking) return { booking: await updateBooking(booking.id, body) }
      if (fields.frequency === 'once') return { booking: await createBooking(body) }
      return { series: await createRecurring({ ...body, occurrenceCount: Number(fields.occurrenceCount) }) }
    },
    onSuccess: result => {
      if (result.booking) {
        queryClient.setQueryData(['bookings', 'detail', result.booking.id], result.booking)
        invalidateBookingViews(queryClient)
        navigate(`/bookings/${result.booking.id}`, { state: { notice: booking ? 'Booking updated.' : 'Booking created.' } })
      } else if (result.series) {
        invalidateBookingViews(queryClient)
        setSeries(result.series)
      }
    },
    onError: error => setError('root', { message: errorMessage(error) }),
  })

  if (series) {
    const summary = [
      { count: series.occurrences.filter(occurrence => occurrence.booking?.status === 2).length, label: 'confirmed' },
      { count: series.occurrences.filter(occurrence => occurrence.booking?.status === 1).length, label: 'pending approval' },
      { count: series.occurrences.filter(occurrence => !occurrence.booking).length, label: 'not booked' },
    ].filter(result => result.count > 0)

    return (
      <>
        <PageHeading title="Recurring booking results" />
        <div className="wbp-panel p-3 p-md-4">
          <p role="status">{summary.map(result => `${result.count} ${result.label}`).join(' · ')}</p>
          <div className="table-responsive">
            <table className="table align-middle mb-0">
              <caption className="visually-hidden">Results for each weekly occurrence</caption>
              <thead>
                <tr>
                  <th scope="col">Date</th>
                  <th scope="col">Time</th>
                  <th scope="col">Status</th>
                  <th scope="col">Details</th>
                </tr>
              </thead>
              <tbody>
                {series.occurrences.map(occurrence => {
                  const { date, time } = formatOccurrence(occurrence.startTimeUtc, occurrence.endTimeUtc)
                  return (
                    <tr key={occurrence.number}>
                      <th scope="row" className="text-nowrap">{date}</th>
                      <td className="text-nowrap">{time}</td>
                      <td>{occurrence.booking
                        ? <StatusBadge status={occurrence.booking.status} resourceType={resources[0].type} />
                        : <span className="badge text-bg-danger">Not booked</span>}</td>
                      <td>{occurrence.booking
                        ? <Link to={`/bookings/${occurrence.booking.id}`} aria-label={`View booking for ${date}`}>View</Link>
                        : occurrence.message?.trim() || (occurrence.error === 'Conflict'
                          ? 'A booking conflict prevented this occurrence.' : 'This occurrence could not be booked.')}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
          <Link className="btn btn-outline-primary mt-3" to="/bookings">My bookings</Link>
        </div>
      </>
    )
  }

  if (!policy.data) {
    if (policy.isPending) return <LoadingState message="Loading booking limits..." />
    return <ErrorState message={errorMessage(policy.error)} retry={() => { void policy.refetch() }} />
  }

  const settings = policy.data
  const maximumOccurrences = Math.min(4, settings.maximumWeeklyRecurrenceOccurrences, Math.floor(settings.maximumDaysAheadToBook / 7) + 1)
  const selectedResource = resources.find(resource => resource.id === resourceId)
  const maximumDuration = selectedResource?.type === 2 ? settings.maximumDeskBookingDurationInMinutes : settings.maximumRoomBookingDurationInMinutes
  const repeats = !booking && frequency === 'weekly' ? Number(occurrenceCount) : 1
  const earliestStart = nextBookingMinute(now)
  const latestStart = latestBookingStart(now, settings.maximumDaysAheadToBook, repeats)
  const startTime = parseLocalDateTime(startInput)?.getTime()
  const minimumEnd = Math.max(startTime ?? earliestStart, earliestStart) + millisecondsPerMinute
  const latestSupportedEnd = lastSupportedBookingTime - (repeats - 1) * 7 * millisecondsPerDay
  const maximumEnd = startTime === undefined ? latestSupportedEnd : Math.min(latestSupportedEnd, startTime + maximumDuration * millisecondsPerMinute)

  return (
    <>
      <PageHeading title={booking ? 'Edit booking' : 'Book a workspace'} />
      <form className="wbp-panel wbp-auth-panel p-3 p-md-4" noValidate onSubmit={handleSubmit(fields => {
        const valid = validateForm(formSchema, fields, setError)
        if (!valid || save.isPending) return
        const start = new Date(valid.start).getTime()
        const end = new Date(valid.end).getTime()
        const submittedAt = Date.now()
        if (repeats > maximumOccurrences) {
          setError('occurrenceCount', { message: `Choose at most ${maximumOccurrences} weekly occurrences.` })
          return
        }
        if (start < submittedAt) {
          setError('start', { message: 'Choose a start time that has not passed.' })
          return
        }
        if (start > latestBookingStart(submittedAt, settings.maximumDaysAheadToBook, repeats)) {
          const subject = repeats > 1 ? 'All occurrences' : 'The booking'
          setError('start', { message: `${subject} must start within ${settings.maximumDaysAheadToBook} days.` })
          return
        }
        if (end > latestSupportedEnd || end - start > maximumDuration * millisecondsPerMinute) {
          setError('end', { message: end > latestSupportedEnd ? 'Choose an earlier end time.' : `This workspace can be booked for at most ${maximumDuration} minutes.` })
          return
        }
        save.mutate(valid)
      })}>
        {errors.root?.message && <ErrorState message={errors.root.message} />}
        {booking ? (
          <div className="mb-3">
            <label className="form-label" htmlFor="booking-resource">Workspace</label>
            <select id="booking-resource" className={`form-select ${errors.resourceId ? 'is-invalid' : ''}`}
              aria-invalid={!!errors.resourceId} aria-describedby={errors.resourceId ? 'booking-resource-error' : undefined}
              {...register('resourceId')}>
              {!resources.some(resource => resource.id === booking.resourceId) &&
                <option value={booking.resourceId} disabled>{booking.resourceName} (inactive)</option>}
              {resources.map(resource => <option value={resource.id} key={resource.id}>{resource.name}</option>)}
            </select>
            {errors.resourceId && <div className="invalid-feedback" id="booking-resource-error">{errors.resourceId.message}</div>}
          </div>
        ) : <h2 className="h5 mb-3 text-break">{resources[0].name}</h2>}
        {([{ name: 'start', label: 'Start date and time' }, { name: 'end', label: 'End date and time' }] as const).map(field => (
          <div className="mb-3" key={field.name}>
            <label className="form-label" htmlFor={`booking-${field.name}`}>{field.label}</label>
            <input className={`form-control ${errors[field.name] ? 'is-invalid' : ''}`} type="datetime-local" required
              min={localDateTimeInput(new Date(field.name === 'start' ? earliestStart : minimumEnd))}
              max={localDateTimeInput(new Date(field.name === 'start' ? latestStart : maximumEnd))}
              id={`booking-${field.name}`} aria-invalid={!!errors[field.name]}
              aria-describedby={errors[field.name] ? `booking-${field.name}-error` : undefined} {...register(field.name)} />
            {errors[field.name] && <div className="invalid-feedback" id={`booking-${field.name}-error`}>{errors[field.name]?.message}</div>}
          </div>
        ))}
        {!booking && (
          <>
            <fieldset className="mb-3">
              <legend className="h6">Booking frequency</legend>
              <div className="form-check">
                <input className="form-check-input" id="booking-once" type="radio" value="once" {...register('frequency')} />
                <label className="form-check-label" htmlFor="booking-once">One-time booking</label>
              </div>
              <div className="form-check">
                <input className="form-check-input" id="booking-weekly" type="radio" value="weekly" disabled={maximumOccurrences < 2} {...register('frequency')} />
                <label className="form-check-label" htmlFor="booking-weekly">Repeat weekly</label>
              </div>
            </fieldset>
            {frequency === 'weekly' && (
              <div className="mb-3">
                <label className="form-label" htmlFor="occurrences">Number of weeks</label>
                <select className={`form-select ${errors.occurrenceCount ? 'is-invalid' : ''}`} id="occurrences"
                  aria-invalid={!!errors.occurrenceCount} aria-describedby={errors.occurrenceCount ? 'recurrence-error recurrence-help' : 'recurrence-help'}
                  {...register('occurrenceCount')}>
                  {[2, 3, 4].map(count => <option key={count} value={count} disabled={count > maximumOccurrences}>{count} weeks</option>)}
                </select>
                {errors.occurrenceCount && <div className="invalid-feedback" id="recurrence-error">{errors.occurrenceCount.message}</div>}
                <p id="recurrence-help" className="form-text">Includes the initial booking. The time repeats every seven days in UTC.</p>
              </div>
            )}
          </>
        )}
        <div className="d-flex flex-wrap gap-2">
          <button className="btn btn-primary" type="submit" disabled={save.isPending}>
            <WorkspaceIcon name={booking ? "save" : "booking"} /> {save.isPending ? 'Saving...' : booking ? 'Save changes' : 'Confirm booking'}
          </button>
          <Link className="btn btn-outline-secondary" to={booking ? `/bookings/${booking.id}` : '/availability'}>Back</Link>
        </div>
      </form>
    </>
  )
}
