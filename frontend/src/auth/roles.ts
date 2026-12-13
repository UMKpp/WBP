import type { CurrentUser, Role } from '../types/auth'

export function canAccess(user: CurrentUser, role: Role) {
  return user.roles.includes('Admin') ||
    (role !== 'Admin' && user.roles.includes('Manager')) ||
    (role === 'Employee' && user.roles.includes('Employee'))
}

export function dashboardPath(user: CurrentUser) {
  if (user.roles.includes('Admin')) return '/dashboard/admin'
  if (user.roles.includes('Manager')) return '/dashboard/manager'
  return '/dashboard/employee'
}
