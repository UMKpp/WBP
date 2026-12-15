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
import { errorMessage } from '../services/apiClient'
import { createBooking, createRecurring, getBooking, getCatalog, getResource, updateBooking } from '../services/bookingApi'
import { canChangeBooking, formatDateTime, localDateTimeInput, parseLocalDateTime } from '../services/bookingDates'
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
  const { control, register, handleSubmit, setError, formState: { errors } } = useForm<BookingFields>({ defaultValues: initial })
  const frequency = useWatch({ control, name: 'frequency' })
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
    return (
      <>
        <PageHeading title="Recurring booking results" />
        <div className="wbp-panel p-3 p-md-4">
          <p role="status">{series.occurrences.filter(occurrence => occurrence.booking).length} of {series.occurrences.length} occurrences booked.</p>
          <ol className="list-group list-group-numbered">
            {series.occurrences.map(occurrence => (
              <li className="list-group-item" key={occurrence.number}>
                <strong>{formatDateTime(occurrence.startTimeUtc)} to {formatDateTime(occurrence.endTimeUtc)}</strong>
                <div className="d-flex flex-wrap gap-2 align-items-center mt-1">
                  {occurrence.booking ? (
                    <><StatusBadge status={occurrence.booking.status} resourceType={resources[0].type} /><Link to={`/bookings/${occurrence.booking.id}`}>View booking</Link></>
                  ) : (
                    <><span className="badge text-bg-danger">{occurrence.error === 'Conflict' ? 'Conflict' : 'Not booked'}</span>
                      <span>{occurrence.message ?? 'This occurrence could not be booked.'}</span></>
                  )}
                </div>
              </li>
            ))}
          </ol>
          <Link className="btn btn-outline-primary mt-3" to="/bookings">My bookings</Link>
        </div>
      </>
    )
  }

  return (
    <>
      <PageHeading title={booking ? 'Edit booking' : 'Book a workspace'} />
      <form className="wbp-panel wbp-auth-panel p-3 p-md-4" noValidate onSubmit={handleSubmit(fields => {
        const valid = validateForm(formSchema, fields, setError)
        if (valid) save.mutate(valid)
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
                <input className="form-check-input" id="booking-weekly" type="radio" value="weekly" {...register('frequency')} />
                <label className="form-check-label" htmlFor="booking-weekly">Repeat weekly</label>
              </div>
            </fieldset>
            {frequency === 'weekly' && (
              <div className="mb-3">
                <label className="form-label" htmlFor="occurrences">Number of weeks</label>
                <select className="form-select" id="occurrences" aria-describedby="recurrence-help" {...register('occurrenceCount')}>
                  <option value="2">2 weeks</option>
                  <option value="3">3 weeks</option>
                  <option value="4">4 weeks</option>
                </select>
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
