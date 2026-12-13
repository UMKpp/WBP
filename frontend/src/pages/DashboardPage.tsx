import { Navigate } from 'react-router'
import { dashboardPath } from '../auth/roles'
import { useAuth } from '../hooks/useAuth'

export function DashboardRedirect() {
  const auth = useAuth()
  return <Navigate to={auth.status === 'authenticated' ? dashboardPath(auth.user) : '/login'} replace />
}
