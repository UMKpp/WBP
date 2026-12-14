import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { PageHeading, Pagination } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getNotifications, markNotificationRead } from '../services/bookingApi'
import { formatDateTime } from '../services/bookingDates'

export function NotificationsPage() {
  const [page, setPage] = useState(1)
  const [unreadOnly, setUnreadOnly] = useState(false)
  const queryClient = useQueryClient()
  const result = useQuery({
    queryKey: ['notifications', page, unreadOnly],
    queryFn: ({ signal }) => getNotifications(page, unreadOnly, signal),
  })
  const mark = useMutation({
    mutationFn: markNotificationRead,
    onSuccess: () => {
      if (unreadOnly && result.data?.items.length === 1 && page > 1) setPage(page - 1)
      void queryClient.invalidateQueries({ queryKey: ['notifications'] })
    },
  })

  return (
    <>
      <PageHeading title="Notifications" />
      <div className="form-check mb-3">
        <input className="form-check-input" id="unread-only" type="checkbox" checked={unreadOnly}
          onChange={event => { setUnreadOnly(event.target.checked); setPage(1) }} />
        <label className="form-check-label" htmlFor="unread-only">Unread only</label>
      </div>
      {mark.isError && <ErrorState message={errorMessage(mark.error)} />}
      {result.isPending && <LoadingState message="Loading notifications..." />}
      {result.isError && <ErrorState message={errorMessage(result.error)} retry={() => { void result.refetch() }} />}
      {result.data && (
        <>
          {result.data.items.length ? (
            <ul className="list-unstyled d-grid gap-2">
              {result.data.items.map(notification => (
                <li key={notification.id} className="wbp-panel p-3">
                  <div className="d-flex flex-wrap justify-content-between align-items-center gap-2">
                    <p className={`mb-0 text-break ${notification.isRead ? '' : 'fw-semibold'}`}>{notification.message}</p>
                    <span className={`badge ${notification.isRead ? 'bg-secondary-subtle text-secondary-emphasis' : 'bg-primary-subtle text-primary-emphasis'}`}>
                      {notification.isRead ? 'Read' : 'Unread'}
                    </span>
                  </div>
                  <p className="small text-body-secondary mt-1 mb-2">{formatDateTime(notification.createdAtUtc)}</p>
                  <div className="d-flex flex-wrap align-items-center gap-2">
                    {!notification.isRead && <button className="btn btn-sm btn-outline-secondary" type="button"
                      disabled={mark.isPending} onClick={() => mark.mutate(notification.id)}><WorkspaceIcon name="approved" /> Mark as read</button>}
                  </div>
                </li>
              ))}
            </ul>
          ) : <EmptyState title={unreadOnly ? 'No unread notifications' : 'No notifications yet'} />}
          <Pagination result={result.data} changePage={setPage} label="Notification pages" />
        </>
      )}
    </>
  )
}
