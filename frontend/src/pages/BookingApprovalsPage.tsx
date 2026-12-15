import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { PageHeading, Pagination } from '../components/BookingUi'
import { BookingSuccessAlert, EmptyState, ErrorState, LoadingState } from '../components/States'
import { TeamBookingList, teamBookingEmptyHint } from '../components/TeamBookingList'
import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { invalidateBookingViews } from '../hooks/bookingQueries'
import { useAuth } from '../hooks/useAuth'
import { ApiError, errorMessage } from '../services/apiClient'
import { decideBooking, getTeamBookings } from '../services/managerApi'
import type { BookingDecision, TeamBooking } from '../services/managerApi'

const approvalQueryKey = ['team-bookings', 'approvals']
const pageSize = 20

export function BookingApprovalsPage() {
  const [page, setPage] = useState(1)
  const [confirmation, setConfirmation] = useState<TeamBooking>()
  const [reason, setReason] = useState('')
  const [notice, setNotice] = useState('')
  const queryClient = useQueryClient()
  const auth = useAuth()
  const managerId = auth.status === 'authenticated' ? auth.user.id : undefined
  const pending = useQuery({
    queryKey: approvalQueryKey,
    queryFn: async ({ signal }) => {
      const bookings: TeamBooking[] = []
      for (let nextPage = 1; ; nextPage++) {
        const result = await getTeamBookings(nextPage, 1, signal, 100)
        bookings.push(...result.items)
        if (!result.items.length || nextPage * result.pageSize >= result.totalCount) break
      }
      return bookings.sort((first, second) => Date.parse(first.booking.startTimeUtc) - Date.parse(second.booking.startTimeUtc))
    },
  })
  const save = useMutation({
    mutationFn: ({ bookingId, decision, reason }: { bookingId: string; decision: BookingDecision; reason: string }) =>
      decideBooking(bookingId, decision, reason),
    onSuccess: (_, { bookingId, decision }) => {
      queryClient.setQueryData<TeamBooking[]>(approvalQueryKey, bookings =>
        bookings?.filter(item => item.booking.id !== bookingId))
      setConfirmation(undefined)
      setNotice(decision === 1 ? 'Booking approved.' : 'Booking rejected.')
      invalidateBookingViews(queryClient)
    },
    onError: error => {
      if (error instanceof ApiError && (error.status === 404 || error.status === 409)) {
        setConfirmation(undefined)
        invalidateBookingViews(queryClient)
      }
    },
  })
  const totalCount = pending.data?.length ?? 0
  const visiblePage = Math.min(page, Math.max(1, Math.ceil(totalCount / pageSize)))
  const visibleBookings = pending.data?.slice((visiblePage - 1) * pageSize, visiblePage * pageSize) ?? []

  return (
    <>
      <PageHeading title="Booking approvals" />
      {notice && <BookingSuccessAlert key={save.submittedAt} message={notice} />}
      {save.isError && <ErrorState message={errorMessage(save.error)} />}
      {pending.isPending && <LoadingState message="Loading approval requests..." />}
      {pending.isError && <ErrorState message={errorMessage(pending.error)} retry={() => { void pending.refetch() }} />}
      {pending.data && (
        <>
          {visibleBookings.length ? (
            <section className="wbp-panel px-3 px-md-4">
              <TeamBookingList items={visibleBookings} actions={item => {
                const { booking, userId } = item
                if (userId === managerId) return <p className="small text-body-secondary mb-0 mt-2">You cannot decide on your own booking.</p>
                if (Date.parse(booking.startTimeUtc) <= Date.now()) return <p className="small text-body-secondary mb-0 mt-2">This booking has already started.</p>
                if (confirmation?.booking.id === booking.id) {
                  return <form className="border rounded p-3 mt-3" aria-label={`Reject booking for ${item.fullName}`}
                    onSubmit={event => {
                      event.preventDefault()
                      if (!save.isPending && reason.trim()) save.mutate({ bookingId: booking.id, decision: 2, reason })
                    }}>
                    <p className="fw-semibold">Reject this booking?</p>
                    <label htmlFor="decision-reason" className="form-label">Reason for rejection (required)</label>
                    <textarea autoFocus required id="decision-reason" className="form-control mb-3" rows={2} maxLength={500}
                      value={reason} onChange={event => setReason(event.target.value)} disabled={save.isPending} />
                    <div className="d-flex flex-wrap gap-2">
                      <button className="btn btn-danger" type="submit" disabled={save.isPending || !reason.trim()}>
                        {save.isPending ? 'Submitting...' : 'Confirm rejection'}
                      </button>
                      <button className="btn btn-outline-secondary" type="button" disabled={save.isPending}
                        onClick={() => setConfirmation(undefined)}>Go back</button>
                    </div>
                  </form>
                }
                return <div className="d-flex flex-wrap gap-2 mt-2">
                  <button type="button" className="btn btn-sm btn-outline-primary" disabled={save.isPending}
                    onClick={() => {
                      setConfirmation(undefined)
                      setNotice('')
                      save.mutate({ bookingId: booking.id, decision: 1, reason: '' })
                    }}><WorkspaceIcon name="approved" /> Approve</button>
                  <button type="button" className="btn btn-sm btn-outline-danger" disabled={save.isPending}
                    onClick={() => {
                      save.reset()
                      setNotice('')
                      setReason('')
                      setConfirmation(item)
                    }}><WorkspaceIcon name="rejected" /> Reject</button>
                </div>
              }} />
            </section>
          ) : <EmptyState title="No pending approval requests">{teamBookingEmptyHint}</EmptyState>}
          <Pagination result={{ items: visibleBookings, page: visiblePage, pageSize, totalCount }}
            changePage={next => { if (!save.isPending) { setConfirmation(undefined); setPage(next) } }} label="Approval pages" />
        </>
      )}
    </>
  )
}
