import { Navigate, Outlet } from 'react-router'
import { ErrorState, LoadingState } from '../components/States'
import { useAuth } from '../hooks/useAuth'
import type { Role } from '../types/auth'
import { canAccess } from './roles'
import { restoreSession } from './session'

export function ProtectedRoute({ role }: { role?: Role }) {
  const auth = useAuth()
  if (auth.status === 'checking') return <LoadingState message="Checking your session…" />
  if (auth.status === 'unavailable') {
    return (
      <main className="container py-5">
        <ErrorState message="The workspace service is unreachable." retry={() => { void restoreSession() }} />
      </main>
    )
  }
  if (auth.status !== 'authenticated') return <Navigate to="/login" replace />
  if (role && !canAccess(auth.user, role)) return <Navigate to="/forbidden" replace />
  return <Outlet />
}
