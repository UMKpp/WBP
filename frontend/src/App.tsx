import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { lazy, Suspense, useEffect, useState } from 'react'
import { Navigate, Outlet, Route, Routes } from 'react-router'
import { ProtectedRoute } from './auth/ProtectedRoute'
import { getAuthState, restoreSession, subscribe } from './auth/session'
import { PublicLayout } from './components/PublicLayout'
import { WorkspaceLayout } from './components/WorkspaceLayout'
import { LoadingState } from './components/States'
import { AvailabilityPage } from './pages/AvailabilityPage'
import { BookingApprovalsPage } from './pages/BookingApprovalsPage'
import { BookingDetailsPage } from './pages/BookingDetailsPage'
import { EditBookingPage, NewBookingPage } from './pages/BookingFormPage'
import { BookingsPage } from './pages/BookingsPage'
import { ChangePasswordPage } from './pages/ChangePasswordPage'
import { DashboardRedirect } from './pages/DashboardPage'
import { AdminDashboardPage } from './pages/AdminDashboardPage'
import { AdminCatalogPage } from './pages/AdminCatalogPage'
import { AdminPolicyPage } from './pages/AdminPolicyPage'
import { EmployeeDashboardPage } from './pages/EmployeeDashboardPage'
import { HomePage } from './pages/HomePage'
import { LoginPage } from './pages/LoginPage'
import { ManagerDashboardPage } from './pages/ManagerDashboardPage'
import { NotificationsPage } from './pages/NotificationsPage'
import { RegistrationPage } from './pages/RegistrationPage'
import { ForbiddenPage, NotFoundPage } from './pages/RouteMessagePage'
import { TeamBookingsPage } from './pages/TeamBookingsPage'
import { ApiError } from './services/apiClient'

const AdminResourcesPage = lazy(() => import('./pages/AdminResourcesPage').then(module => ({ default: module.AdminResourcesPage })))
const AdminUsersPage = lazy(() => import('./pages/AdminUsersPage').then(module => ({ default: module.AdminUsersPage })))
const AdminReportsPage = lazy(() => import('./pages/AdminReportsPage').then(module => ({ default: module.AdminReportsPage })))

function activeUserId() {
  const auth = getAuthState()
  return auth.status === 'authenticated' ? auth.user.id : undefined
}

export function App() {
  const [queryClient] = useState(() => new QueryClient({
    defaultOptions: {
      queries: {
        retry: (attempt, error) =>
          !(error instanceof ApiError && error.status >= 400 && error.status < 500) && attempt < 1,
      },
    },
  }))

  useEffect(() => {
    let previousUserId = activeUserId()
    const unsubscribe = subscribe(() => {
      const userId = activeUserId()
      if (previousUserId !== userId) {
        queryClient.clear()
        previousUserId = userId
      }
    })
    void restoreSession()
    return unsubscribe
  }, [queryClient])

  return (
    <QueryClientProvider client={queryClient}>
      <Routes>
        <Route element={<PublicLayout />}>
          <Route path="/" element={<HomePage />} />
          <Route path="/login" element={<LoginPage />} />
          <Route path="/register" element={<RegistrationPage />} />
          <Route path="*" element={<NotFoundPage />} />
        </Route>

        <Route element={<ProtectedRoute />}>
          <Route element={<WorkspaceLayout />}>
            <Route path="/dashboard" element={<DashboardRedirect />} />
            <Route path="/account/password" element={<ChangePasswordPage />} />
            <Route path="/forbidden" element={<ForbiddenPage />} />
            <Route element={<ProtectedRoute role="Employee" />}>
              <Route path="/dashboard/employee" element={<EmployeeDashboardPage />} />
              <Route path="/availability" element={<AvailabilityPage />} />
              <Route path="/bookings" element={<BookingsPage key="upcoming" />} />
              <Route path="/bookings/history" element={<BookingsPage key="history" view="history" />} />
              <Route path="/bookings/calendar" element={<BookingsPage key="calendar" view="calendar" />} />
              <Route path="/bookings/new" element={<NewBookingPage />} />
              <Route path="/bookings/:bookingId" element={<BookingDetailsPage />} />
              <Route path="/bookings/:bookingId/edit" element={<EditBookingPage />} />
              <Route path="/calendar" element={<Navigate to="/bookings/calendar" replace />} />
              <Route path="/notifications" element={<NotificationsPage />} />
            </Route>
            <Route element={<ProtectedRoute role="Manager" />}>
              <Route path="/dashboard/manager" element={<ManagerDashboardPage />} />
              <Route path="/manager/bookings" element={<TeamBookingsPage />} />
              <Route path="/manager/approvals" element={<BookingApprovalsPage />} />
            </Route>
            <Route element={<ProtectedRoute role="Admin" />}>
              <Route element={<Suspense fallback={<LoadingState />}><Outlet /></Suspense>}>
                <Route path="/dashboard/admin" element={<AdminDashboardPage />} />
                <Route path="/admin/offices" element={<AdminCatalogPage key="offices" kind="offices" />} />
                <Route path="/admin/floors" element={<AdminCatalogPage key="floors" kind="floors" />} />
                <Route path="/admin/resources" element={<AdminResourcesPage />} />
                <Route path="/admin/amenities" element={<AdminCatalogPage key="amenities" kind="amenities" />} />
                <Route path="/admin/users" element={<AdminUsersPage />} />
                <Route path="/admin/policy" element={<AdminPolicyPage />} />
                <Route path="/admin/reports" element={<AdminReportsPage />} />
              </Route>
            </Route>
          </Route>
        </Route>
      </Routes>
    </QueryClientProvider>
  )
}
