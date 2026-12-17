import icons from '../assets/workspace-icons.svg'

const iconNames = [
  'dashboard', 'building', 'layers', 'chair', 'monitor', 'users', 'settings', 'chart',
  'logout', 'profile', 'inactive', 'add', 'menu', 'search', 'clock', 'calendar',
  'notifications', 'approved', 'rejected', 'edit', 'delete', 'previous', 'next', 'booking',
  'save', 'close', 'addUser',
] as const

export type WorkspaceIconName = typeof iconNames[number]

export function WorkspaceIcon({ name }: { name: WorkspaceIconName }) {
  return (
    <svg className="wbp-icon" viewBox="0 0 16 16" aria-hidden="true" focusable="false">
      <use href={icons + '#' + name} />
    </svg>
  )
}
