import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useForm } from 'react-hook-form'
import { Link } from 'react-router'
import { z } from 'zod'
import { validateForm } from '../components/AuthForm'
import { PageHeading } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getAvailability, getCatalog } from '../services/bookingApi'
import type { AvailabilityFilters } from '../services/bookingApi'
import { formatDateTime, formatTime, localDateTimeInput, nextLocalDate, parseLocalDateTime } from '../services/bookingDates'
import type { AvailabilitySlot } from '../types/bookings'

const searchSchema = z.object({
  officeId: z.string(),
  date: z.string().min(1, 'Choose a date.'),
  startTime: z.string().min(1, 'Choose a start time.'),
  endTime: z.string().min(1, 'Choose an end time.'),
  type: z.enum(['1', '2']),
  minimumCapacity: z.string().refine(value => !value ||
    (/^\d+$/.test(value) && Number(value) >= 1 && Number(value) <= 2147483647), 'Enter a positive whole number.'),
  amenityIds: z.array(z.string()),
}).superRefine((fields, context) => {
  if (!fields.date || !fields.startTime || !fields.endTime) return
  const start = parseLocalDateTime(`${fields.date}T${fields.startTime}`)
  const end = parseLocalDateTime(`${fields.date}T${fields.endTime}`)
  if (!start) context.addIssue({ code: 'custom', path: ['startTime'], message: 'Choose a valid local start time.' })
  if (!end || (start && end <= start)) {
    context.addIssue({ code: 'custom', path: ['endTime'], message: 'End time must be after start time on the same local date.' })
  }
})

function bookingLink(resourceId: string, slot: AvailabilitySlot) {
  const start = Math.ceil(Math.max(Date.parse(slot.startTimeUtc), Date.now()) / 60_000) * 60_000
  const lastMinute = Math.floor(Date.parse(slot.endTimeUtc) / 60_000) * 60_000
  if (!slot.isAvailable || lastMinute <= start) return null
  const end = Math.min(start + 60 * 60_000, lastMinute)
  return `/bookings/new?${new URLSearchParams({ resourceId, start: new Date(start).toISOString(), end: new Date(end).toISOString() })}`
}

export function AvailabilityPage() {
  const [filters, setFilters] = useState<AvailabilityFilters>()
  const offices = useQuery({ queryKey: ['catalog', 'offices'], queryFn: ({ signal }) => getCatalog('offices', signal) })
  const amenities = useQuery({ queryKey: ['catalog', 'amenities'], queryFn: ({ signal }) => getCatalog('amenities', signal) })
  const availability = useQuery({
    queryKey: ['availability', filters],
    queryFn: ({ signal }) => getAvailability(filters!, signal),
    enabled: !!filters,
  })
  const { register, handleSubmit, setError, formState: { errors } } = useForm<z.infer<typeof searchSchema>>({
    defaultValues: {
      officeId: '', type: '1', minimumCapacity: '', amenityIds: [],
      date: nextLocalDate(localDateTimeInput(new Date()).slice(0, 10), 1), startTime: '09:00', endTime: '17:00',
    },
  })

  const submit = handleSubmit(fields => {
    const valid = validateForm(searchSchema, fields, setError)
    if (!valid) return
    const next = {
      officeId: valid.officeId, type: valid.type, minimumCapacity: valid.minimumCapacity, amenityIds: valid.amenityIds,
      startTimeUtc: new Date(`${valid.date}T${valid.startTime}`).toISOString(),
      endTimeUtc: new Date(`${valid.date}T${valid.endTime}`).toISOString(),
    }
    if (filters && JSON.stringify(filters) === JSON.stringify(next)) {
      void availability.refetch()
    } else {
      setFilters(next)
    }
  })

  return (
    <>
      <PageHeading title="Find a workspace" />
      {(offices.isPending || amenities.isPending) && <LoadingState message="Loading search filters..." />}
      {(offices.isError || amenities.isError) && (
        <ErrorState message={errorMessage(offices.error ?? amenities.error)}
          retry={() => { void offices.refetch(); void amenities.refetch() }} />
      )}
      {offices.data && amenities.data && (
        <form className="wbp-panel p-3 p-md-4 mb-4" noValidate onSubmit={submit}>
          <div className="row g-3">
            <div className="col-12 col-md-6 col-xl-4">
              <label htmlFor="office" className="form-label">Office</label>
              <select id="office" className="form-select" {...register('officeId')}>
                <option value="">All offices</option>
                {offices.data.map(office => <option key={office.id} value={office.id}>{office.name}</option>)}
              </select>
            </div>
            <div className="col-12 col-md-6 col-xl-4">
              <label htmlFor="resource-type" className="form-label">Resource type</label>
              <select id="resource-type" className="form-select" {...register('type')}>
                <option value="1">Room</option><option value="2">Desk</option>
              </select>
            </div>
            <div className="col-12 col-md-6 col-xl-4">
              <label htmlFor="minimum-capacity" className="form-label">Minimum capacity</label>
              <input id="minimum-capacity" type="number" min={1} step={1}
                className={`form-control ${errors.minimumCapacity ? 'is-invalid' : ''}`}
                aria-invalid={!!errors.minimumCapacity} aria-describedby={errors.minimumCapacity ? 'capacity-error' : undefined}
                {...register('minimumCapacity')} />
              {errors.minimumCapacity && <div className="invalid-feedback" id="capacity-error">{errors.minimumCapacity.message}</div>}
            </div>
            {([
              { name: 'date', label: 'Date', type: 'date' },
              { name: 'startTime', label: 'Start time', type: 'time' },
              { name: 'endTime', label: 'End time', type: 'time' },
            ] as const).map(field => (
              <div className="col-12 col-md-6 col-xl-4" key={field.name}>
                <label htmlFor={field.name} className="form-label">{field.label}</label>
                <input id={field.name} type={field.type} required
                  className={`form-control ${errors[field.name] ? 'is-invalid' : ''}`}
                  aria-invalid={!!errors[field.name]} aria-describedby={errors[field.name] ? `${field.name}-error` : undefined}
                  {...register(field.name)} />
                {errors[field.name] && <div className="invalid-feedback" id={`${field.name}-error`}>{errors[field.name]?.message}</div>}
              </div>
            ))}
          </div>
          {amenities.data.length > 0 && (
            <fieldset className="mt-3">
              <legend className="h6">Required amenities</legend>
              <div className="d-flex flex-wrap gap-3">
                {amenities.data.map(amenity => (
                  <div key={amenity.id} className="form-check">
                    <input id={`amenity-${amenity.id}`} className="form-check-input" type="checkbox"
                      value={amenity.id} {...register('amenityIds')} />
                    <label className="form-check-label" htmlFor={`amenity-${amenity.id}`}>{amenity.name}</label>
                  </div>
                ))}
              </div>
            </fieldset>
          )}
          <button className="btn btn-primary mt-4" type="submit" disabled={availability.isFetching}><WorkspaceIcon name="search" /> Search availability</button>
        </form>
      )}
      {filters && availability.isFetching && <LoadingState message="Checking availability..." />}
      {availability.isError && <ErrorState message={errorMessage(availability.error)}
        retry={() => { void availability.refetch() }} />}
      {availability.data?.length === 0 && <EmptyState title="No matching resources">Try a different office or fewer filters.</EmptyState>}
      {availability.data && availability.data.length > 0 && (
        <section aria-label="Availability results" className="d-grid gap-3">
          {filters && <h2 className="h5 mb-0">Availability from {formatDateTime(filters.startTimeUtc)} to {formatDateTime(filters.endTimeUtc)}</h2>}
          {availability.data.map(({ resource, slots }) => (
            <article key={resource.id} className="wbp-panel p-3 p-md-4">
              <h3 className="h5 text-break">{resource.name}</h3>
              <p className="text-body-secondary mb-1">
                {resource.type === 1 ? 'Room' : 'Desk'} · Capacity {resource.capacity}
                {officeName(offices.data, resource.officeId)}
              </p>
              <p className="small text-body-secondary">{resource.amenities.map(amenity => amenity.name).join(', ') || 'No amenities listed'}</p>
              <ul className="list-group list-group-flush">
                {slots.map(slot => {
                  const link = bookingLink(resource.id, slot)
                  return (
                    <li key={slot.startTimeUtc} className="list-group-item bg-transparent px-0 d-flex flex-wrap align-items-center gap-2">
                      <span className={`badge ${slot.isAvailable ? 'bg-success-subtle text-success-emphasis' : 'bg-secondary-subtle text-secondary-emphasis'}`}>
                        {slot.isAvailable ? 'Available' : 'Unavailable'}
                      </span>
                      <span>{formatTime(slot.startTimeUtc)} to {formatTime(slot.endTimeUtc)}</span>
                      {link && <Link className="btn btn-sm btn-outline-primary ms-sm-auto" to={link}><WorkspaceIcon name="booking" /> Book {resource.name}</Link>}
                    </li>
                  )
                })}
              </ul>
            </article>
          ))}
        </section>
      )}
    </>
  )
}

function officeName(offices: { id: string; name: string }[] | undefined, id: string) {
  const name = offices?.find(office => office.id === id)?.name
  return name ? ` · ${name}` : ''
}
