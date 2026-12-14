import { NavLink } from 'react-router'
import { WorkspaceIcon } from './WorkspaceIcon'

const sections = [
  { label: 'Workspace', links: [
    { path: '/admin/offices', label: 'Offices', icon: 'building' },
    { path: '/admin/floors', label: 'Floors', icon: 'layers' },
    { path: '/admin/resources', label: 'Resources', icon: 'chair' },
    { path: '/admin/amenities', label: 'Amenities', icon: 'monitor' },
  ] },
  { label: 'Administration', links: [
    { path: '/admin/users', label: 'Users and teams', icon: 'users' },
    { path: '/admin/policy', label: 'Booking policy', icon: 'settings' },
    { path: '/admin/reports', label: 'Utilization reports', icon: 'chart' },
  ] },
] as const

export function AdminNavigation({ onNavigate }: { onNavigate: () => void }) {
  return (
    <>
      <NavLink to="/dashboard/admin" end className="nav-link" onClick={onNavigate}>
        <WorkspaceIcon name="dashboard" /> Dashboard
      </NavLink>
      {sections.map(section => (
        <div key={section.label} className="d-grid gap-1 mt-3">
          <h2 className="wbp-admin-nav-heading mb-1">{section.label}</h2>
          {section.links.map(link => (
            <NavLink key={link.path} to={link.path} className="nav-link" onClick={onNavigate}>
              <WorkspaceIcon name={link.icon} /> {link.label}
            </NavLink>
          ))}
        </div>
      ))}
    </>
  )
}
