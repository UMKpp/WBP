import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { Link } from 'react-router'
import { AdminTable } from '../components/AdminUi'
import { Pagination, StatusBadge } from '../components/BookingUi'
import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { DashboardSummaryCard } from '../components/DashboardSummaryCard'
import { EmptyState, ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getAdminPage } from '../services/adminApi'
import { formatDate, formatTime } from '../services/bookingDates'

const summaryCards = [
  { label: 'Total offices', icon: 'building', path: '/admin/offices' },
  { label: 'Active resources', icon: 'chair', path: '/admin/resources?isActive=true' },
  { label: 'Inactive resources', icon: 'inactive', path: '/admin/resources?isActive=false' },
  { label: 'Total users', icon: 'users', path: '/admin/users' },
] as const

const quickActions = [
  { label: 'Add office', path: '/admin/offices', icon: 'building', create: true },
  { label: 'Add resource', path: '/admin/resources', icon: 'add', create: true },
  { label: 'Manage users', path: '/admin/users', icon: 'users', create: false },
  { label: 'View reports', path: '/admin/reports', icon: 'chart', create: false },
] as const

export function AdminDashboardPage() {
  const [bookingPage, setBookingPage] = useState(1)
  const upcoming = useQuery({
    queryKey: ['admin', 'upcoming-bookings', bookingPage],
    queryFn: ({ signal }) => getAdminPage('admin/bookings/upcoming', { page: bookingPage }, signal),
  })
  const summary = useQuery({ queryKey: ['admin', 'overview'], queryFn: async ({ signal }) => {
    const counts = await Promise.all([
      getAdminPage('offices', { pageSize: 1 }, signal),
      getAdminPage('resources', { pageSize: 1, isActive: true }, signal),
      getAdminPage('resources', { pageSize: 1, isActive: false }, signal),
      getAdminPage('users', { pageSize: 1 }, signal),
    ])
    return counts.map(page => page.totalCount)
  } })
  return (
    <div className="wbp-dashboard">
      <header className="mb-4">
        <h1 className="mb-0">Admin Dashboard</h1>
      </header>
      {summary.isPending && <LoadingState message="Loading workspace counts..." />}
      {summary.isError && <ErrorState message={errorMessage(summary.error)} retry={() => { void summary.refetch() }} />}
      {summary.data && (
        <dl className="wbp-dashboard-grid mb-4">
          {summaryCards.map(({ label, icon, path }, index) => (
            <DashboardSummaryCard key={label} label={label} icon={icon} count={summary.data[index]} to={path} />
          ))}
        </dl>
      )}
      <section className="mb-4" aria-labelledby="admin-upcoming-bookings">
        <h2 className="mb-3" id="admin-upcoming-bookings">Upcoming bookings</h2>
        {upcoming.isPending && <LoadingState message="Loading upcoming bookings..." />}
        {upcoming.isError && <ErrorState message={errorMessage(upcoming.error)} retry={() => { void upcoming.refetch() }} />}
        {upcoming.data && <>
          {upcoming.data.items.length ? (
            <AdminTable headings={['Employee', 'Resource', 'Location', 'Booking date', 'Booking time', 'Status']}
              label="Upcoming bookings">
              {upcoming.data.items.map(booking => {
                const startDate = formatDate(booking.startTimeUtc)
                const endDate = formatDate(booking.endTimeUtc)
                return <tr key={booking.id}>
                  <th scope="row" className="text-break">{booking.employeeName}</th>
                  <td className="text-break">{booking.resourceName}</td>
                  <td>{booking.officeName} - Floor {booking.floorNumber}</td>
                  <td>{startDate === endDate ? startDate : `${startDate} - ${endDate}`}</td>
                  <td>{formatTime(booking.startTimeUtc)} - {formatTime(booking.endTimeUtc)}</td>
                  <td><StatusBadge status={booking.status} resourceType={booking.resourceType} /></td>
                </tr>
              })}
            </AdminTable>
          ) : <EmptyState title="No upcoming bookings" />}
          <Pagination result={upcoming.data} changePage={setBookingPage} label="Upcoming booking pages" />
        </>}
      </section>
      <nav className="d-lg-none" aria-labelledby="admin-quick-actions">
        <h2 className="h5 fw-semibold mb-3" id="admin-quick-actions">Quick actions</h2>
        <div className="wbp-dashboard-grid">
          {quickActions.map(({ path, label, icon, create }) => (
            <Link key={path} to={path} state={create ? { create } : undefined}
              className="wbp-panel wbp-admin-action text-decoration-none fw-medium">
              <WorkspaceIcon name={icon} /> {label}
            </Link>
          ))}
        </div>
      </nav>
    </div>
  )
}
