import { WorkspaceIcon } from '../components/WorkspaceIcon'
﻿import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link } from 'react-router'
import { PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { TeamBookingList, teamBookingEmptyHint } from '../components/TeamBookingList'
import { invalidateBookingViews } from '../hooks/bookingQueries'
import { useAuth } from '../hooks/useAuth'
import { ApiError, errorMessage } from '../services/apiClient'
import { decideBooking, getTeamBookings } from '../services/managerApi'
import type { BookingDecision } from '../services/managerApi'

interface PendingDecision {
  bookingId: string
  decision: BookingDecision
}

export function BookingApprovalsPage() {
  const [page, setPage] = useState(1)
  const [confirmation, setConfirmation] = useState<PendingDecision>()
  const [reason, setReason] = useState('')
  const [notice, setNotice] = useState('')
  const queryClient = useQueryClient()
  const auth = useAuth()
  const managerId = auth.status === 'authenticated' ? auth.user.id : undefined
  const pending = useQuery({
    queryKey: ['team-bookings', 'approvals', page],
    queryFn: ({ signal }) => getTeamBookings(page, 1, signal),
  })
  const save = useMutation({
    mutationFn: ({ bookingId, decision }: PendingDecision) => decideBooking(bookingId, decision, reason),
    onSuccess: (_, { decision }) => {
      setConfirmation(undefined)
      setNotice(decision === 1 ? 'Booking approved.' : 'Booking rejected.')
      if (pending.data?.items.length === 1 && page > 1) setPage(page - 1)
      invalidateBookingViews(queryClient)
    },
    onError: error => {
      if (error instanceof ApiError && (error.status === 404 || error.status === 409)) {
        setConfirmation(undefined)
        invalidateBookingViews(queryClient)
      }
    },
  })

  function choose(bookingId: string, decision: BookingDecision) {
    save.reset()
    setNotice('')
    setReason('')
    setConfirmation({ bookingId, decision })
  }

  return (
    <>
      <PageHeading title="Booking approvals">
        <Link className="btn btn-outline-primary" to="/manager/bookings">View team bookings</Link>
      </PageHeading>
      {notice && <p className="alert alert-success" role="status">{notice}</p>}
      {save.isError && <ErrorState message={errorMessage(save.error)} />}
      {pending.isPending && <LoadingState message="Loading approval requests..." />}
      {pending.isError && <ErrorState message={errorMessage(pending.error)} retry={() => { void pending.refetch() }} />}
      {pending.data && (
        <>
          {pending.data.items.length ? (
            <section className="wbp-panel px-3 px-md-4">
              <TeamBookingList items={pending.data.items} actions={item => {
                if (item.userId === managerId) return <p className="small text-body-secondary mb-0 mt-2">You cannot decide on your own booking.</p>
                if (Date.parse(item.booking.startTimeUtc) <= Date.now()) return <p className="small text-body-secondary mb-0 mt-2">This booking has already started.</p>
                if (confirmation?.bookingId === item.booking.id) {
                  const action = confirmation.decision === 1 ? 'Approve' : 'Reject'
                  return (
                    <form className="border rounded p-3 mt-3" aria-label={`${action} booking for ${item.fullName}`}
                      onSubmit={event => { event.preventDefault(); if (!save.isPending) save.mutate(confirmation) }}>
                      <p className="fw-semibold">{action} this booking?</p>
                      <label htmlFor="decision-reason" className="form-label">Reason (optional)</label>
                      <textarea id="decision-reason" className="form-control mb-3" rows={2} maxLength={500}
                        value={reason} onChange={event => setReason(event.target.value)} disabled={save.isPending} />
                      <div className="d-flex flex-wrap gap-2">
                        <button className={`btn ${confirmation.decision === 1 ? 'btn-primary' : 'btn-danger'}`}
                          type="submit" disabled={save.isPending}>
                          {save.isPending ? 'Submitting...' : `Confirm ${action.toLowerCase()}`}
                        </button>
                        <button className="btn btn-outline-secondary" type="button" disabled={save.isPending}
                          onClick={() => setConfirmation(undefined)}>Go back</button>
                      </div>
                    </form>
                  )
                }
                return (
                  <div className="d-flex flex-wrap gap-2 mt-2">
                    <button type="button" className="btn btn-sm btn-outline-primary" disabled={save.isPending}
                      onClick={() => choose(item.booking.id, 1)}><WorkspaceIcon name="approved" /> Approve</button>
                    <button type="button" className="btn btn-sm btn-outline-danger" disabled={save.isPending}
                      onClick={() => choose(item.booking.id, 2)}><WorkspaceIcon name="rejected" /> Reject</button>
                  </div>
                )
              }} />
            </section>
          ) : <EmptyState title="No pending approval requests">{teamBookingEmptyHint}</EmptyState>}
          <Pagination result={pending.data} changePage={next => { if (!save.isPending) { setConfirmation(undefined); setPage(next) } }}
            label="Approval pages" />
        </>
      )}
    </>
  )
}
