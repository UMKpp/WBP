import { WorkspaceIcon } from '../components/WorkspaceIcon'
﻿import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { PageHeading } from '../components/BookingUi'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { TeamBookingList, teamBookingEmptyHint } from '../components/TeamBookingList'
import { useAuth } from '../hooks/useAuth'
import { errorMessage } from '../services/apiClient'
import { getPlannedTeamBookings } from '../services/managerApi'

export function ManagerDashboardPage() {
  const auth = useAuth()
  const pending = useQuery({ queryKey: ['team-bookings', 'planned', 1],
    queryFn: ({ signal }) => getPlannedTeamBookings(1, signal) })
  const upcoming = useQuery({ queryKey: ['team-bookings', 'planned', 2],
    queryFn: ({ signal }) => getPlannedTeamBookings(2, signal) })
  const managerId = auth.status === 'authenticated' ? auth.user.id : undefined

  return (
    <>
      <PageHeading title="Manager dashboard" />
      <nav className="d-flex flex-wrap gap-2 mb-4" aria-label="Manager shortcuts">
        <Link className="btn btn-primary" to="/manager/approvals"><WorkspaceIcon name="approved" /> Review approvals</Link>
        <Link className="btn btn-outline-secondary" to="/manager/bookings"><WorkspaceIcon name="users" /> View team bookings</Link>
        <Link className="btn btn-outline-secondary" to="/dashboard/employee"><WorkspaceIcon name="dashboard" /> Open my workspace</Link>
      </nav>
      {pending.data?.length === 0 && upcoming.data?.length === 0 && (
        <p className="text-body-secondary">{teamBookingEmptyHint}</p>
      )}
      <div className="row g-3">
        {([{
          dateOnly: false, title: 'Pending approval requests', query: pending, items: pending.data?.filter(item => item.userId !== managerId),
          empty: 'No pending requests to review.', path: '/manager/approvals', link: 'View approval queue',
        }, {
          dateOnly: true, title: 'Upcoming approved team bookings', query: upcoming, items: upcoming.data,
          empty: 'No upcoming approved team bookings.', path: '/manager/bookings?status=2', link: 'View approved bookings',
        }]).map(section => (
          <section className="col-12 col-xl-6" key={section.title}>
            <div className="wbp-panel p-3 p-md-4 h-100">
              <h2 className="h5">{section.title}</h2>
              {section.query.isPending && <LoadingState />}
              {section.query.isError && (
                <ErrorState message={errorMessage(section.query.error)} retry={() => { void section.query.refetch() }} />
              )}
              {section.items && (
                <>
                  <p className="text-body-secondary mb-1"><strong>{section.items.length}</strong> total</p>
                  {section.items.length
                    ? <TeamBookingList items={section.items.slice(0, 5)} dateOnly={section.dateOnly} />
                    : <EmptyState title={section.empty} />}
                  <Link to={section.path} className="d-inline-block mt-2">{section.link}</Link>
                </>
              )}
            </div>
          </section>
        ))}
      </div>
    </>
  )
}
