import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { useEffect, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { useForm, useWatch } from 'react-hook-form'
import { Link } from 'react-router'
import { z } from 'zod'
import { validateForm } from '../components/AuthForm'
import { PageHeading } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { useBookingLimits } from '../hooks/useBookingLimits'
import { errorMessage } from '../services/apiClient'
import { getAvailability, getCatalog } from '../services/bookingApi'
import type { AvailabilityFilters } from '../services/bookingApi'
import {
  formatDateTime, formatTime, latestBookingStart, localDateTimeInput, millisecondsPerMinute, nextBookingMinute,
  nextLocalDate, parseLocalDateTime,
} from '../services/bookingDates'
import type { Floor } from '../services/adminApi'
import type { AvailabilitySlot, Resource } from '../types/bookings'

const searchSchema = z.object({
  officeId: z.string(),
  roomId: z.string(),
  date: z.string().min(1, 'Choose a date.'),
  startTime: z.string().min(1, 'Choose a start time.'),
  endTime: z.string().min(1, 'Choose an end time.'),
  type: z.enum(['', '1', '2']),
  minimumCapacity: z.string().refine(value => !value ||
    (/^\d+$/.test(value) && Number(value) >= 1 && Number(value) <= 2147483647), 'Enter a positive whole number.'),
  amenityIds: z.array(z.string()),
}).superRefine((fields, context) => {
  if (!fields.type) context.addIssue({ code: 'custom', path: ['type'], message: 'Choose Room or Desk.' })
  if (fields.type === '1' && !fields.roomId) context.addIssue({ code: 'custom', path: ['roomId'], message: 'Select a room.' })
  if (!fields.date || !fields.startTime || !fields.endTime) return
  const start = parseLocalDateTime(`${fields.date}T${fields.startTime}`)
  const end = parseLocalDateTime(`${fields.date}T${fields.endTime}`)
  if (!start) context.addIssue({ code: 'custom', path: ['startTime'], message: 'Choose a valid local start time.' })
  if (!end || (start && end <= start)) {
    context.addIssue({ code: 'custom', path: ['endTime'], message: 'End time must be after start time on the same local date.' })
  }
})

function bookingLink(resourceId: string, slot: AvailabilitySlot, now: number, latestStart: number, maximumDuration: number) {
  const start = nextBookingMinute(Math.max(Date.parse(slot.startTimeUtc), now))
  const lastMinute = Math.floor(Date.parse(slot.endTimeUtc) / millisecondsPerMinute) * millisecondsPerMinute
  if (!slot.isAvailable || lastMinute <= start || start > latestStart) return null
  const end = Math.min(start + Math.min(60, maximumDuration) * millisecondsPerMinute, lastMinute)
  return `/bookings/new?${new URLSearchParams({ resourceId, start: new Date(start).toISOString(), end: new Date(end).toISOString() })}`
}

export function AvailabilityPage() {
  const [filters, setFilters] = useState<AvailabilityFilters>()
  const { policy, now } = useBookingLimits()
  const earliestStart = localDateTimeInput(new Date(nextBookingMinute(now)))
  const latestStartTime = policy.data ? latestBookingStart(now, policy.data.maximumDaysAheadToBook) : undefined
  const latestStart = latestStartTime === undefined ? undefined : localDateTimeInput(new Date(latestStartTime))
  const earliestDate = earliestStart.slice(0, 10)
  const earliestTime = earliestStart.slice(11)
  const defaultDate = earliestTime === '23:59' ? nextLocalDate(earliestDate, 1) : earliestDate
  const defaultStart = defaultDate === earliestDate && earliestTime > '09:00' ? earliestTime : '09:00'
  const offices = useQuery({ queryKey: ['catalog', 'offices'], queryFn: ({ signal }) => getCatalog('offices', signal) })
  const amenities = useQuery({ queryKey: ['catalog', 'amenities'], queryFn: ({ signal }) => getCatalog('amenities', signal) })
  const rooms = useQuery({
    queryKey: ['catalog', 'meeting-rooms'],
    queryFn: ({ signal }) => getCatalog<Resource>('resources?isActive=true&type=1', signal),
  })
  const floors = useQuery({ queryKey: ['catalog', 'floors'], queryFn: ({ signal }) => getCatalog<Floor>('floors', signal) })
  const availability = useQuery({
    queryKey: ['availability', filters],
    queryFn: ({ signal }) => getAvailability(filters!, signal),
    enabled: !!filters,
  })
  const { control, register, handleSubmit, setValue, clearErrors, setError, formState: { errors } } = useForm<z.infer<typeof searchSchema>>({
    defaultValues: {
      officeId: '', roomId: '', type: '', minimumCapacity: '', amenityIds: [],
      date: defaultDate, startTime: defaultStart, endTime: defaultStart < '17:00' ? '17:00' : '23:59',
    },
  })

  const [officeId, resourceType, roomId, searchDate, searchStart] = useWatch({
    control, name: ['officeId', 'type', 'roomId', 'date', 'startTime'],
  })
  const selectedStart = parseLocalDateTime(`${searchDate}T${searchStart}`)
  const minimumEnd = selectedStart ? localDateTimeInput(new Date(selectedStart.getTime() + millisecondsPerMinute)) : undefined
  const isRoom = resourceType === '1'
  const isDesk = resourceType === '2'
  const desks = useQuery({
    queryKey: ['catalog', 'active-desks'],
    queryFn: ({ signal }) => getCatalog<Resource>('resources?isActive=true&type=2', signal),
    enabled: isDesk,
  })
  const deskCapacities = [...new Set((desks.data ?? [])
    .filter(desk => !officeId || desk.officeId === officeId)
    .map(desk => desk.capacity))].sort((first, second) => first - second)
  const floorNumbers = new Map(floors.data?.map(floor => [floor.id, floor.floorNumber]))
  const roomGroups = (offices.data ?? []).map(office => ({
    ...office,
    rooms: (rooms.data ?? []).filter(room => room.officeId === office.id).sort((first, second) =>
      (floorNumbers.get(first.floorId) ?? 0) - (floorNumbers.get(second.floorId) ?? 0) || first.name.localeCompare(second.name)),
  })).filter(office => office.rooms.length > 0)
  const matchingRooms = (rooms.data ?? []).filter(room =>
    !officeId || room.officeId === officeId)
  const matchingRoomIds = new Set(matchingRooms.map(room => room.id))
  const isSelectedRoomValid = matchingRoomIds.has(roomId)

  useEffect(() => {
    if (rooms.data && roomId && !isSelectedRoomValid) {
      setValue('roomId', '')
      setFilters(undefined)
    }
  }, [rooms.data, roomId, isSelectedRoomValid, setValue])

  function selectRoom(room: Resource) {
    setValue('officeId', room.officeId)
    setValue('type', '1')
    setValue('roomId', room.id)
    setValue('minimumCapacity', '')
    clearErrors(['type', 'minimumCapacity', 'roomId'])
    setFilters(undefined)
  }

  const submit = handleSubmit(fields => {
    const valid = validateForm(searchSchema, { ...fields, roomId: isSelectedRoomValid ? fields.roomId : '', minimumCapacity: fields.minimumCapacity ?? '' }, setError)
    if (!valid || !policy.data) return
    const start = new Date(`${valid.date}T${valid.startTime}`)
    const submittedAt = Date.now()
    if (start.getTime() < submittedAt) {
      setError('startTime', { message: 'Choose a start time that has not passed.' })
      return
    }
    if (start.getTime() > latestBookingStart(submittedAt, policy.data.maximumDaysAheadToBook)) {
      setError('startTime', { message: `Choose a start within ${policy.data.maximumDaysAheadToBook} days.` })
      return
    }
    const next = {
      officeId: valid.officeId, type: valid.type, amenityIds: valid.amenityIds,
      minimumCapacity: valid.type === '2' ? valid.minimumCapacity : '',
      resourceId: valid.type === '1' && isSelectedRoomValid ? valid.roomId : undefined,
      startTimeUtc: start.toISOString(),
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
      {policy.isPending && <LoadingState message="Loading booking limits..." />}
      {policy.isError && <ErrorState message={errorMessage(policy.error)} retry={() => { void policy.refetch() }} />}
      {(offices.isError || amenities.isError) && (
        <ErrorState message={errorMessage(offices.error ?? amenities.error)}
          retry={() => { void offices.refetch(); void amenities.refetch() }} />
      )}
      {offices.data && amenities.data && (
        <form className="wbp-panel p-3 p-md-4 mb-4" noValidate onSubmit={submit}>
          <div className="row g-3">
            <div className="col-12 col-md-6 col-xl-4">
              <label htmlFor="office" className="form-label">Office</label>
              <select id="office" className="form-select" {...register('officeId', { onChange: () => {
                if (isDesk) setValue('minimumCapacity', '')
                setFilters(undefined)
              } })}>
                <option value="">All offices</option>
                {offices.data.map(office => <option key={office.id} value={office.id}>{office.name}</option>)}
              </select>
            </div>
            <div className="col-12 col-md-6 col-xl-4">
              <label htmlFor="resource-type" className="form-label">Resource type</label>
              <select id="resource-type" className={`form-select ${errors.type ? 'is-invalid' : ''}`}
                aria-invalid={!!errors.type} aria-describedby={errors.type ? 'resource-type-error' : undefined}
                {...register('type', { onChange: () => {
                  setValue('minimumCapacity', '')
                  setValue('roomId', '')
                  clearErrors(['type', 'minimumCapacity', 'roomId'])
                  setFilters(undefined)
                } })}>
                <option value="" disabled hidden />
                <option value="1">Room</option><option value="2">Desk</option>
              </select>
              {errors.type && <div className="invalid-feedback" id="resource-type-error">{errors.type.message}</div>}
            </div>
            {isDesk && (
              <div className="col-12 col-md-6 col-xl-4">
                <label htmlFor="minimum-capacity" className="form-label">Capacity needed</label>
                <select id="minimum-capacity" className="form-select" disabled={!desks.data}
                  {...register('minimumCapacity')}>
                  <option value=""></option>
                  {deskCapacities.map(capacity => <option key={capacity} value={capacity}>{capacity} {capacity === 1 ? 'person' : 'people'}</option>)}
                </select>
                {desks.isError && <ErrorState message={errorMessage(desks.error)} retry={() => { void desks.refetch() }} />}
              </div>
            )}
            {isRoom && (
              <div className="col-12 col-md-6 col-xl-4">
                <label htmlFor="meeting-room" className="form-label">Room name</label>
                <select id="meeting-room" className={`form-select ${errors.roomId ? 'is-invalid' : ''}`} value={isSelectedRoomValid ? roomId : ''}
                  aria-invalid={!!errors.roomId} aria-describedby={errors.roomId ? 'meeting-room-error' : undefined}
                  disabled={!rooms.data} {...register('roomId', { onChange: () => { clearErrors('roomId'); setFilters(undefined) } })}>
                  <option value="" disabled hidden />
                  {roomGroups.flatMap(office => {
                    const floorIds = new Set(office.rooms.map(room => room.floorId))
                    return [...floorIds].map(floorId => {
                      const floorNumber = floorNumbers.get(floorId)
                      const options = office.rooms.filter(room => room.floorId === floorId && matchingRoomIds.has(room.id))
                      return options.length > 0 && (
                        <optgroup key={floorId} label={floorNumber === undefined ? office.name : `${office.name} - Floor ${floorNumber}`}>
                          {options.map(room => <option key={room.id} value={room.id}>{room.name} - {room.capacity} people</option>)}
                        </optgroup>
                      )
                    })
                  })}
                </select>
                {errors.roomId && <div className="invalid-feedback" id="meeting-room-error">{errors.roomId.message}</div>}
              </div>
            )}
            {([
              { name: 'date', label: 'Date', type: 'date', min: earliestDate, max: latestStart?.slice(0, 10) },
              { name: 'startTime', label: 'Start time', type: 'time',
                min: searchDate === earliestDate ? earliestTime : undefined,
                max: searchDate === latestStart?.slice(0, 10) ? latestStart?.slice(11) : undefined },
              { name: 'endTime', label: 'End time', type: 'time',
                min: minimumEnd?.slice(0, 10) === searchDate ? minimumEnd?.slice(11) : undefined, max: undefined },
            ] as const).map(field => (
              <div className="col-12 col-md-6 col-xl-4" key={field.name}>
                <label htmlFor={field.name} className="form-label">{field.label}</label>
                <input id={field.name} type={field.type} min={field.min} max={field.max} required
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
          <button className="btn btn-primary mt-4" type="submit" disabled={availability.isFetching || !policy.data}><WorkspaceIcon name="search" /> Search availability</button>
        </form>
      )}
      <details className="wbp-panel p-3 p-md-4 mb-4 wbp-room-guide">
        <summary className="fw-semibold"><WorkspaceIcon name="chair" /> Meeting room capacity guide</summary>
        {(rooms.isPending || floors.isPending) && <LoadingState message="Loading meeting rooms..." />}
        {(rooms.isError || floors.isError) && <ErrorState message={errorMessage(rooms.error ?? floors.error)}
          retry={() => { void rooms.refetch(); void floors.refetch() }} />}
        {rooms.data && !roomGroups.length && <p className="text-body-secondary mt-3 mb-0">No active meeting rooms.</p>}
        {roomGroups.map(office => (
          <section className="mt-3" key={office.id}>
            <h2 className="h6 fw-semibold">{office.name} office</h2>
            <div className="wbp-dashboard-grid">
              {office.rooms.map(room => {
                const floorNumber = floorNumbers.get(room.floorId)
                const isSelected = isRoom && isSelectedRoomValid && room.id === roomId
                return (
                  <button type="button" key={room.id} className={`wbp-panel wbp-room-option text-start p-3 ${isSelected ? 'is-selected' : ''}`}
                    aria-pressed={isSelected} onClick={() => selectRoom(room)}>
                    <span className="d-block fw-semibold text-break">{room.name}</span>
                    <span className="small text-body-secondary d-flex flex-wrap gap-3">
                      {floorNumber !== undefined && <span>Floor {floorNumber}</span>}
                      <span><WorkspaceIcon name="users" /> {room.capacity} people</span>
                    </span>
                  </button>
                )
              })}
            </div>
          </section>
        ))}
      </details>
      {filters && availability.isFetching && <LoadingState message="Checking availability..." />}
      {availability.isError && <ErrorState message={errorMessage(availability.error)}
        retry={() => { void availability.refetch() }} />}
      {availability.data?.length === 0 && <EmptyState title="No matching resources" />}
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
                  const link = policy.data && latestStartTime !== undefined ? bookingLink(resource.id, slot, now, latestStartTime,
                    resource.type === 2 ? policy.data.maximumDeskBookingDurationInMinutes : policy.data.maximumRoomBookingDurationInMinutes) : null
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
