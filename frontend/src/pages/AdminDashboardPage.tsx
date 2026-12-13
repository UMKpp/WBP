import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { PageHeading } from '../components/BookingUi'
import { ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getAdminPage } from '../services/adminApi'

export const adminLinks = [
  { path: '/admin/offices', label: 'Offices' },
  { path: '/admin/floors', label: 'Floors' },
  { path: '/admin/resources', label: 'Resources' },
  { path: '/admin/amenities', label: 'Amenities' },
  { path: '/admin/users', label: 'Users and teams' },
  { path: '/admin/policy', label: 'Booking policy' },
  { path: '/admin/reports', label: 'Utilization reports' },
]

export function AdminDashboardPage() {
  const summary = useQuery({ queryKey: ['admin', 'overview'], queryFn: async ({ signal }) => {
    const counts = await Promise.all([
      getAdminPage('offices', { pageSize: 1 }, signal),
      getAdminPage('resources', { pageSize: 1, isActive: true }, signal),
      getAdminPage('resources', { pageSize: 1, isActive: false }, signal),
      getAdminPage('users', { pageSize: 1 }, signal),
    ])
    return counts.map(page => page.totalCount)
  } })
  return <>
    <PageHeading title="Admin dashboard" />
    {summary.isPending && <LoadingState message="Loading workspace counts..." />}
    {summary.isError && <ErrorState message={errorMessage(summary.error)} retry={() => { void summary.refetch() }} />}
    {summary.data && <dl className="row g-2 mb-4">
      {['Offices', 'Active resources', 'Inactive resources', 'Users'].map((label, index) => (
        <div className="col-6 col-xl-3" key={label}><div className="wbp-panel p-3 h-100">
          <dt>{label}</dt><dd className="h3 mb-0">{summary.data[index]}</dd>
        </div></div>
      ))}
    </dl>}
    <nav className="d-flex flex-wrap gap-2" aria-label="Administration shortcuts">
      {adminLinks.map(link => <Link key={link.path} to={link.path} className="btn btn-outline-primary">{link.label}</Link>)}
    </nav>
  </>
}
