import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useLocation, useParams } from 'react-router'
import { z } from 'zod'
import { BookingStatusLabel, PageHeading, Pagination, StatusBadge } from '../components/BookingUi'
import { BookingSuccessAlert, EmptyState, ErrorState, LoadingState } from '../components/States'
import { useAuth } from '../hooks/useAuth'
import { invalidateBookingViews } from '../hooks/bookingQueries'
import { errorMessage } from '../services/apiClient'
import { cancelBooking, getAudit, getBooking } from '../services/bookingApi'
import { canChangeBooking, formatDateTime } from '../services/bookingDates'

const auditSnapshot = z.object({
  resourceId: z.string().optional(),
  startTimeUtc: z.string().optional(),
  endTimeUtc: z.string().optional(),
  status: z.string().optional(),
  reason: z.string().nullish(),
})

const bookingDateFormat = new Intl.DateTimeFormat('en-US', { dateStyle: 'medium' })
const bookingTimeFormat = new Intl.DateTimeFormat('en-US', { hour: 'numeric', minute: '2-digit', hour12: true })

function formatBookingPeriod(startTimeUtc?: string, endTimeUtc?: string) {
  if (!startTimeUtc || !endTimeUtc) return undefined
  const start = new Date(startTimeUtc)
  const end = new Date(endTimeUtc)
  if (!Number.isFinite(start.getTime()) || !Number.isFinite(end.getTime())) return undefined

  const startDate = bookingDateFormat.format(start)
  const endDate = bookingDateFormat.format(end)
  return {
    date: startDate === endDate ? startDate : `${startDate} - ${endDate}`,
    time: `${bookingTimeFormat.format(start)} - ${bookingTimeFormat.format(end)}`,
  }
}

function readSnapshot(text: string | null) {
  if (!text) return undefined
  try {
    const result = auditSnapshot.safeParse(JSON.parse(text))
    return result.success ? result.data : undefined
  } catch {
    return undefined
  }
}

type AuditSnapshot = z.infer<typeof auditSnapshot>

function describeAudit(before?: AuditSnapshot, after?: AuditSnapshot) {
  const changes: string[] = []
  if (before?.resourceId && after?.resourceId && before.resourceId !== after.resourceId) changes.push('Workspace changed')
  const bookedPeriod = formatBookingPeriod(after?.startTimeUtc, after?.endTimeUtc)
  if (bookedPeriod && (after?.startTimeUtc !== before?.startTimeUtc || after?.endTimeUtc !== before?.endTimeUtc)) {
    const previousPeriod = formatBookingPeriod(before?.startTimeUtc, before?.endTimeUtc)
    if (previousPeriod && previousPeriod.date !== bookedPeriod.date) {
      changes.push(`Previous booking date: ${previousPeriod.date}`, `Previous booking time: ${previousPeriod.time}`)
    }
    changes.push(`Booking date: ${bookedPeriod.date}`)
    if (previousPeriod?.date === bookedPeriod.date) changes.push(`Previous booking time: ${previousPeriod.time}`)
    changes.push(`Booking time: ${bookedPeriod.time}`)
  }
  if (after?.reason) changes.push(`Reason: ${after.reason}`)
  return changes
}

export function BookingDetailsPage() {
  const { bookingId = '' } = useParams()
  const queryClient = useQueryClient()
  const auth = useAuth()
  const location = useLocation()
  const [auditPage, setAuditPage] = useState(1)
  const [confirming, setConfirming] = useState(false)
  const [cancelled, setCancelled] = useState(false)
  const booking = useQuery({ queryKey: ['bookings', 'detail', bookingId], queryFn: ({ signal }) => getBooking(bookingId, signal) })
  const audit = useQuery({ queryKey: ['bookings', 'audit', bookingId, auditPage], queryFn: ({ signal }) => getAudit(bookingId, auditPage, signal),
    enabled: !!booking.data })
  const cancel = useMutation({
    mutationFn: () => cancelBooking(bookingId),
    onSuccess: updated => {
      queryClient.setQueryData(['bookings', 'detail', bookingId], updated)
      invalidateBookingViews(queryClient)
      setConfirming(false)
      setCancelled(true)
    },
  })

  if (booking.isPending) return <LoadingState message="Loading booking..." />
  if (booking.isError) {
    return <><ErrorState message={errorMessage(booking.error)} retry={() => { void booking.refetch() }} /><Link to="/bookings">My bookings</Link></>
  }
  const details = booking.data
  const period = formatBookingPeriod(details.startTimeUtc, details.endTimeUtc)
  const notice: unknown = cancelled ? 'Booking cancelled.' : location.state?.notice
  const ownId = auth.status === 'authenticated' ? auth.user.id : null
  return (
    <>
      <PageHeading title="Booking details"><Link className="btn btn-outline-secondary" to="/bookings">My bookings</Link></PageHeading>
      {typeof notice === 'string' && <BookingSuccessAlert key={`${location.key}-${notice}`} message={notice} />}
      <section className="wbp-panel p-3 p-md-4 mb-4">
        <div className="d-flex flex-wrap align-items-start justify-content-between gap-2 mb-3">
          <h2 className="h4 mb-0 text-break">{details.resourceName}</h2><StatusBadge status={details.status} resourceId={details.resourceId} />
        </div>
        <dl className="row mb-2">
          <dt className="col-sm-3">Booking date</dt><dd className="col-sm-9">{period?.date}</dd>
          <dt className="col-sm-3">Booking time</dt><dd className="col-sm-9">{period?.time}</dd>
          <dt className="col-sm-3">Booking type</dt><dd className="col-sm-9">{details.recurrenceId ? 'Weekly occurrence' : 'Single booking'}</dd>
        </dl>
        {cancel.isError && <ErrorState message={errorMessage(cancel.error)} />}
        {canChangeBooking(details) && !confirming && (
          <div className="d-flex flex-wrap gap-2">
            <Link className="btn btn-outline-primary" to={`/bookings/${details.id}/edit`}><WorkspaceIcon name="edit" /> Edit booking</Link>
            <button className="btn btn-outline-danger" type="button" onClick={() => setConfirming(true)}><WorkspaceIcon name="rejected" /> Cancel booking</button>
          </div>
        )}
        {confirming && (
          <fieldset className="border rounded p-3 mt-3">
            <legend className="h6">Cancel this booking?</legend>
            <p>Cancellation releases the slot and keeps the booking in your history.</p>
            <div className="d-flex flex-wrap gap-2">
              <button className="btn btn-danger" type="button" disabled={cancel.isPending} onClick={() => cancel.mutate()}>
                {cancel.isPending ? 'Cancelling...' : 'Confirm cancellation'}
              </button>
              <button className="btn btn-outline-secondary" type="button" disabled={cancel.isPending}
                onClick={() => { cancel.reset(); setConfirming(false) }}>Keep booking</button>
            </div>
          </fieldset>
        )}
      </section>
      <section className="wbp-panel p-3 p-md-4">
        <h2 className="h5">Booking audit history</h2>
        {audit.isPending && <LoadingState message="Loading audit history..." />}
        {audit.isError && <ErrorState message={errorMessage(audit.error)} retry={() => { void audit.refetch() }} />}
        {audit.data && (
          <>
            {!audit.data.items.length && <p className="mb-0 text-body-secondary">No audit entries recorded.</p>}
            <ol className="list-group list-group-flush">
              {audit.data.items.map(entry => {
                const before = readSnapshot(entry.previousValues)
                const after = readSnapshot(entry.newValues)
                return (
                  <li className="list-group-item px-0 bg-transparent text-break" key={entry.id}>
                    <span className="fw-semibold">{entry.action === 'Approved'
                      ? <BookingStatusLabel status={2} resourceId={after?.resourceId} /> : entry.action}</span>
                    <div className="small text-body-secondary">{formatDateTime(entry.changedAtUtc)} &middot; {entry.changedByUserId === ownId ? 'You' : 'Workspace staff'}</div>
                    {before?.status && after?.status && before.status !== after.status && (
                      <div className="small mt-1">
                        Status: {before.status === 'Approved' ? <BookingStatusLabel status={2} resourceId={before.resourceId} /> : before.status}
                        {' to '}{after.status === 'Approved' ? <BookingStatusLabel status={2} resourceId={after.resourceId} /> : after.status}
                      </div>
                    )}
                    {describeAudit(before, after).map(change => <div className="small mt-1" key={change}>{change}</div>)}
                  </li>
                )
              })}
            </ol>
            <Pagination result={audit.data} changePage={setAuditPage} label="Audit pages" />
          </>
        )}
      </section>
    </>
  )
}
