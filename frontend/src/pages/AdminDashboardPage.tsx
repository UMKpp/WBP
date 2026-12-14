import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { AdminIcon } from '../components/AdminIcon'
import { ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getAdminPage } from '../services/adminApi'

const summaryCards = [
  { label: 'Total offices', icon: 'building' },
  { label: 'Active resources', icon: 'chair' },
  { label: 'Inactive resources', icon: 'inactive' },
  { label: 'Total users', icon: 'users' },
] as const

const quickActions = [
  { label: 'Add office', path: '/admin/offices', icon: 'building', create: true },
  { label: 'Add resource', path: '/admin/resources', icon: 'add', create: true },
  { label: 'Manage users', path: '/admin/users', icon: 'users', create: false },
  { label: 'View reports', path: '/admin/reports', icon: 'chart', create: false },
] as const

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
  return (
    <div className="wbp-admin-dashboard">
      <header className="mb-4">
        <h1 className="mb-2">Admin dashboard</h1>
        <p className="wbp-admin-muted mb-0">Manage your workspace, resources and users.</p>
      </header>
      {summary.isPending && <LoadingState message="Loading workspace counts..." />}
      {summary.isError && <ErrorState message={errorMessage(summary.error)} retry={() => { void summary.refetch() }} />}
      {summary.data && (
        <dl className="wbp-admin-grid mb-4">
          {summaryCards.map(({ label, icon }, index) => (
            <div className="wbp-panel wbp-admin-summary-card" key={label}>
              <AdminIcon name={icon} />
              <dt className="wbp-admin-muted fw-medium mt-3">{label}</dt>
              <dd className="fs-2 fw-bold mb-0">{summary.data[index]}</dd>
            </div>
          ))}
        </dl>
      )}
      <nav aria-labelledby="admin-quick-actions">
        <h2 className="h5 fw-semibold mb-3" id="admin-quick-actions">Quick actions</h2>
        <div className="wbp-admin-grid">
          {quickActions.map(({ path, label, icon, create }) => (
            <Link key={path} to={path} state={create ? { create } : undefined}
              className="wbp-panel wbp-admin-action text-decoration-none fw-medium">
              <AdminIcon name={icon} /> {label}
            </Link>
          ))}
        </div>
      </nav>
    </div>
  )
}
