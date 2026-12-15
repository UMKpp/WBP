import { Link } from 'react-router'
import { WorkspaceIcon, type WorkspaceIconName } from './WorkspaceIcon'

export function DashboardSummaryCard({ label, icon, count, to }: { label: string; icon: WorkspaceIconName; count: number; to?: string }) {
  return (
    <div className={`wbp-panel wbp-dashboard-summary-card ${to ? 'wbp-dashboard-summary-link position-relative' : ''}`}>
      <WorkspaceIcon name={icon} />
      <dt className="wbp-dashboard-muted fw-medium mt-3">{to ? <Link to={to} className="stretched-link text-reset text-decoration-none">{label}</Link> : label}</dt>
      <dd className="fs-2 fw-bold mb-0">{count}</dd>
    </div>
  )
}
