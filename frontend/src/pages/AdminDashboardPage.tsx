import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router'
import { WorkspaceIcon } from '../components/WorkspaceIcon'
import { DashboardSummaryCard } from '../components/DashboardSummaryCard'
import { ErrorState, LoadingState } from '../components/States'
import { errorMessage } from '../services/apiClient'
import { getAdminPage } from '../services/adminApi'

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
