import { WorkspaceIcon, type WorkspaceIconName } from './WorkspaceIcon'

export function DashboardSummaryCard({ label, icon, count }: { label: string; icon: WorkspaceIconName; count: number }) {
  return (
    <div className="wbp-panel wbp-dashboard-summary-card">
      <WorkspaceIcon name={icon} />
      <dt className="wbp-dashboard-muted fw-medium mt-3">{label}</dt>
      <dd className="fs-2 fw-bold mb-0">{count}</dd>
    </div>
  )
}
