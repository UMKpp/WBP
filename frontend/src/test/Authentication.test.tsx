import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { App } from '../App'
import { changePasswordSchema, registrationSchema } from '../auth/formSchemas'
import { authenticatedRequest, signIn, signOut } from '../auth/session'
import type { Role } from '../types/auth'

const fetchApi = vi.fn<typeof fetch>()
const email = 'employee@wbp.example'
const password = 'Workspace1!'
let role: Role

function json(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

function token(role: Role, name = 'first') {
  const exp = Math.floor(Date.now() / 1000) + 900
  return { accessToken: `header.${btoa(JSON.stringify({ role, name: 'Test Employee', sub: 'test-user', exp }))}.${name}`, expiresInSeconds: 900 }
}

function routePath(input: RequestInfo | URL) {
  return new URL(String(input)).pathname
}

function renderRoute(path: string) {
  render(<MemoryRouter initialEntries={[path]}><App /></MemoryRouter>)
}

beforeEach(() => {
  role = 'Employee'
  fetchApi.mockReset()
  fetchApi.mockImplementation(async (input) => {
    switch (routePath(input)) {
      case '/api/v1/auth/login': return json(token(role))
      case '/api/v1/auth/register':
      case '/api/v1/auth/logout': return new Response(null, { status: 204 })
      case '/api/v1/auth/refresh': return json({ title: 'No active session' }, 401)
      default: throw new Error(`Unexpected request to ${routePath(input)}`)
    }
  })
  vi.stubGlobal('fetch', fetchApi)
})

afterEach(async () => {
  await signOut()
  vi.unstubAllGlobals()
})

test('login validates email before sending a request', async () => {
  renderRoute('/login')
  const emailInput = await screen.findByLabelText('Email address')
  fireEvent.change(emailInput, { target: { value: 'invalid-address' } })
  fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))

  expect(await screen.findByText('Enter a valid email address.')).toBeVisible()
  expect(fetchApi.mock.calls.some(([path]) => routePath(path).endsWith('/login'))).toBe(false)
})

test('successful login uses the refresh cookie contract and opens the employee dashboard', async () => {
  renderRoute('/login')
  fireEvent.change(await screen.findByLabelText('Email address'), { target: { value: email } })
  fireEvent.change(screen.getByLabelText('Password'), { target: { value: password } })
  fireEvent.click(screen.getByRole('button', { name: 'Sign in' }))

  expect(await screen.findByRole('heading', { name: 'Employee dashboard' })).toBeVisible()
  expect(screen.getByRole('link', { name: 'Hello Test' })).toHaveAttribute('href', '/account/password')
  expect(screen.getByRole('link', { name: 'WBP dashboard' })).toHaveAttribute('href', '/dashboard/employee')
  const login = fetchApi.mock.calls.find(([path]) => routePath(path).endsWith('/login'))
  expect(login?.[1]?.credentials).toBe('include')
  expect(new Headers(login?.[1]?.headers).get('X-WBP-CSRF')).toBe('1')
})

test('registration sends only account fields and directs the user to sign in', async () => {
  renderRoute('/register')
  fireEvent.change(await screen.findByLabelText('Full name'), { target: { value: 'Test Employee' } })
  fireEvent.change(screen.getByLabelText('Email address'), { target: { value: email } })
  fireEvent.change(screen.getByLabelText('Password'), { target: { value: password } })
  const confirmation = screen.getByLabelText('Confirm password')
  fireEvent.change(confirmation, { target: { value: 'Different1!' } })
  fireEvent.click(screen.getByRole('button', { name: 'Create account' }))
  expect(await screen.findByText('Passwords must match.')).toBeVisible()
  expect(fetchApi.mock.calls.some(([path]) => routePath(path).endsWith('/register'))).toBe(false)

  fireEvent.change(confirmation, { target: { value: password } })
  fireEvent.click(screen.getByRole('button', { name: 'Create account' }))

  expect(await screen.findByText('Your account is ready. Sign in to continue.')).toBeVisible()
  const registration = fetchApi.mock.calls.find(([path]) => routePath(path).endsWith('/register'))
  expect(JSON.parse(String(registration?.[1]?.body))).toEqual({ fullName: 'Test Employee', email, password })
})

test.each([
  ['Aa1!bcde', false], ['Aa1!bcdefghij', true], ['aa1!bcdef', false],
  ['AA1!BCDEF', false], ['Aaa!bcdef', false], ['Aa1abcdef', false],
  ['Aa1!bcdef', true],
])('registration and password change enforce the same rules for %s', (newPassword, isValid) => {
  expect(registrationSchema.safeParse({
    fullName: 'Test Employee', email, password: newPassword, confirmPassword: newPassword,
  }).success).toBe(isValid)
  expect(changePasswordSchema.safeParse({
    currentPassword: password, newPassword, confirmPassword: newPassword,
  }).success).toBe(isValid)
})

test('change password updates feedback as requirements are met and rejects mismatched confirmation', async () => {
  await signIn({ email, password })
  renderRoute('/account/password')
  const newPassword = await screen.findByLabelText('New password', { exact: true })
  fireEvent.change(newPassword, { target: { value: 'Aa1bcdef' } })
  expect(screen.getByText('Use more than 8 characters.')).toHaveClass('text-secondary-emphasis')
  fireEvent.change(newPassword, { target: { value: 'Aa1bcdefg' } })
  expect(screen.getByText('Use more than 8 characters.')).toHaveClass('text-success-emphasis')
  expect(screen.getByText('Password strength: Strong')).toBeVisible()
  expect(screen.getByText('Include a special character.')).toBeVisible()
  expect(screen.queryByText(/Your password is strong enough/)).toBeNull()

  fireEvent.change(newPassword, { target: { value: password } })
  expect(screen.getByText(/Your password is strong enough/)).toBeVisible()
  expect(screen.queryByText('Include a special character.')).toBeNull()

  fireEvent.change(newPassword, { target: { value: 'Aa1!bcde' } })
  expect(screen.getByText('Use more than 8 characters.')).toBeVisible()
  expect(screen.queryByText(/Your password is strong enough/)).toBeNull()

  fireEvent.change(newPassword, { target: { value: password } })
  fireEvent.change(screen.getByLabelText('Current password'), { target: { value: password } })
  fireEvent.change(screen.getByLabelText('Confirm new password'), { target: { value: 'Different1!' } })
  fireEvent.click(screen.getByRole('button', { name: 'Save password' }))
  expect(await screen.findByText('Passwords must match.')).toBeVisible()
  expect(fetchApi.mock.calls.some(([path]) => routePath(path).endsWith('/change-password'))).toBe(false)
})

test('a guest opening a protected route is sent to sign in', async () => {
  renderRoute('/account/password')
  expect(await screen.findByRole('heading', { name: 'Sign in' })).toBeVisible()
})

test.each([
  ['Employee', '/dashboard/admin', 'Access denied'],
  ['Manager', '/dashboard/manager', 'Manager dashboard'],
  ['Manager', '/dashboard/admin', 'Access denied'],
  ['Admin', '/dashboard/admin', 'Admin dashboard'],
] as const)('%s visiting %s sees %s', async (accountRole, path, heading) => {
  role = accountRole
  await signIn({ email, password })
  renderRoute(path)
  expect(await screen.findByRole('heading', { name: heading })).toBeVisible()
  if (role === 'Employee') expect(screen.queryByRole('link', { name: 'Administration' })).not.toBeInTheDocument()
})

test('simultaneous 401 responses share one refresh, while a 403 leaves the session signed in', async () => {
  await signIn({ email, password })
  const first = token('Employee')
  const renewed = token('Employee', 'renewed')
  let refreshCount = 0
  let finishRefresh!: (response: Response) => void
  const refreshResponse = new Promise<Response>(resolve => { finishRefresh = resolve })
  fetchApi.mockImplementation(async (input, options) => {
    const path = routePath(input)
    if (path.endsWith('/logout')) return new Response(null, { status: 204 })
    if (path.endsWith('/refresh')) {
      refreshCount++
      return refreshResponse
    }
    if (path.endsWith('/users')) return json({ title: 'Forbidden' }, 403)
    const authorization = new Headers(options?.headers).get('Authorization')
    return authorization === `Bearer ${first.accessToken}` ? json({ title: 'Expired' }, 401) : json({ items: [] })
  })

  const requests = Promise.all([authenticatedRequest('bookings'), authenticatedRequest('resources')])
  await waitFor(() => expect(refreshCount).toBe(1))
  finishRefresh(json(renewed))

  await expect(requests).resolves.toEqual([{ items: [] }, { items: [] }])
  await expect(authenticatedRequest('users')).rejects.toMatchObject({ status: 403 })
  expect(refreshCount).toBe(1)
})
