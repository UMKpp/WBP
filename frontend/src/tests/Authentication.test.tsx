import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ProtectedRoute } from '../auth/ProtectedRoute'
import { register, restoreSession, signIn } from '../auth/session'
import { useAuth } from '../hooks/useAuth'
import type { Role } from '../types/auth'
import { LoginPage } from '../pages/LoginPage'
import { RegistrationPage } from '../pages/RegistrationPage'

vi.mock('../hooks/useAuth', () => ({ useAuth: vi.fn() }))
vi.mock('../auth/session', () => ({ signIn: vi.fn(), register: vi.fn(), restoreSession: vi.fn() }))

beforeEach(() => {
  vi.resetAllMocks()
  vi.mocked(useAuth).mockReturnValue({ status: 'anonymous' })
})
afterEach(cleanup)

describe('Authentication forms', () => {
  it('shows login validation errors without submitting invalid credentials', async () => {
    render(<MemoryRouter><LoginPage /></MemoryRouter>)
    fireEvent.change(screen.getByLabelText('Email address'), { target: { value: 'invalid' } })
    fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))

    expect(await screen.findByText('Enter a valid email address.')).toBeVisible()
    expect(screen.getByText('Enter your password.')).toBeVisible()
    expect(signIn).not.toHaveBeenCalled()
  })

  it('requires a strong, matching password and submits only registration fields', async () => {
    const strongPassword = 'Example!123'
    render(
      <MemoryRouter initialEntries={['/register']}>
        <Routes>
          <Route path="/register" element={<RegistrationPage />} />
          <Route path="/login" element={<h1>Sign in page</h1>} />
        </Routes>
      </MemoryRouter>,
    )
    fireEvent.change(screen.getByLabelText('Full name'), { target: { value: 'Test Employee' } })
    fireEvent.change(screen.getByLabelText('Email address'), { target: { value: 'employee@example.test' } })
    const password = screen.getByLabelText('Password', { exact: true })
    const confirmation = screen.getByLabelText('Confirm password')
    const submit = screen.getByRole('button', { name: 'Create account' })
    fireEvent.change(password, { target: { value: 'weak' } })
    fireEvent.change(confirmation, { target: { value: 'weak' } })
    fireEvent.click(submit)

    expect(await screen.findByText('Use more than 8 characters.', { selector: '.invalid-feedback' })).toBeVisible()
    expect(register).not.toHaveBeenCalled()

    fireEvent.change(password, { target: { value: strongPassword } })
    expect(screen.getByRole('status')).toHaveTextContent('Your password is strong enough.')
    fireEvent.click(submit)
    expect(await screen.findByText('Passwords must match.')).toBeVisible()
    expect(register).not.toHaveBeenCalled()

    fireEvent.change(confirmation, { target: { value: strongPassword } })
    fireEvent.click(submit)
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeVisible()
    expect(register).toHaveBeenCalledExactlyOnceWith({
      fullName: 'Test Employee', email: 'employee@example.test', password: strongPassword,
    })
  })
})

function renderProtectedRoute(role: Role) {
  render(
    <MemoryRouter initialEntries={['/restricted']}>
      <Routes>
        <Route element={<ProtectedRoute role={role} />}>
          <Route path="/restricted" element={<h1>Restricted page</h1>} />
        </Route>
        <Route path="/login" element={<h1>Sign in page</h1>} />
        <Route path="/forbidden" element={<h1>Access denied</h1>} />
      </Routes>
    </MemoryRouter>,
  )
}

describe('Protected routes', () => {
  it.each([
    [null, 'Employee', 'Sign in page'],
    ['Employee', 'Manager', 'Access denied'],
    ['Manager', 'Admin', 'Access denied'],
    ['Manager', 'Employee', 'Restricted page'],
    ['Admin', 'Admin', 'Restricted page'],
  ] satisfies [Role | null, Role, string][])('routes %s on a page requiring %s to %s', async (userRole, requiredRole, heading) => {
    if (userRole) vi.mocked(useAuth).mockReturnValue({
      status: 'authenticated', user: { id: 'test-user', roles: [userRole] },
    })

    renderProtectedRoute(requiredRole)

    expect(await screen.findByRole('heading', { name: heading })).toBeVisible()
    if (heading !== 'Restricted page') {
      expect(screen.queryByRole('heading', { name: 'Restricted page' })).not.toBeInTheDocument()
    }
  })

  it('keeps protected content hidden while checking and lets users retry a failed session check', () => {
    vi.mocked(useAuth).mockReturnValue({ status: 'checking' })
    renderProtectedRoute('Employee')
    expect(screen.getByRole('status')).toHaveTextContent(/checking your session/i)
    expect(screen.queryByRole('heading', { name: 'Restricted page' })).not.toBeInTheDocument()
    cleanup()

    vi.mocked(useAuth).mockReturnValue({ status: 'unavailable' })
    renderProtectedRoute('Employee')
    expect(screen.getByRole('alert')).toHaveTextContent('The workspace service is unreachable.')
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(restoreSession).toHaveBeenCalledTimes(1)
  })
})
