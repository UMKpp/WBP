import { fireEvent, render, screen, waitFor } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { App } from '../App'
import { signIn, signOut } from '../auth/session'
import type { TeamBooking } from '../services/managerApi'

const fetchApi = vi.fn<typeof fetch>()
const credentials = { email: 'manager@wbp.example', password: 'Workspace1!' }
const item: TeamBooking = {
  userId: 'employee-id', teamId: 'team-id', fullName: 'Test Employee',
  booking: {
    id: 'request-id', resourceId: 'room-id', resourceName: 'Lotus',
    startTimeUtc: new Date(Date.now() + 3600_000).toISOString(),
    endTimeUtc: new Date(Date.now() + 7200_000).toISOString(), status: 1,
  },
}
let role: 'Employee' | 'Manager'
let pending: TeamBooking[]
let decisionResponse: () => Promise<Response>

function renderApprovals() {
  render(<MemoryRouter initialEntries={['/manager/approvals']}><App /></MemoryRouter>)
}

beforeEach(() => {
  role = 'Manager'
  pending = [item]
  decisionResponse = async () => Response.json(item.booking)
  fetchApi.mockReset()
  fetchApi.mockImplementation(async input => {
    const { pathname } = new URL(String(input))
    if (pathname.endsWith('/auth/login')) {
      const token = btoa(JSON.stringify({ sub: 'manager-id', role, exp: Date.now() / 1000 + 900 }))
      return Response.json({ accessToken: `header.${token}.signature`, expiresInSeconds: 900 })
    }
    if (pathname.endsWith('/auth/logout')) return new Response(null, { status: 204 })
    if (pathname === '/api/v1/manager/bookings') {
      return Response.json({ items: pending, page: 1, pageSize: 20, totalCount: pending.length })
    }
    if (pathname.endsWith('/decision')) return decisionResponse()
    throw new Error(`Unexpected request: ${pathname}`)
  })
  vi.stubGlobal('fetch', fetchApi)
})

afterEach(async () => {
  await signOut()
  vi.unstubAllGlobals()
})

test('an employee cannot open the approval queue or see manager navigation', async () => {
  role = 'Employee'
  await signIn(credentials)
  renderApprovals()

  expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeVisible()
  expect(screen.queryByRole('link', { name: 'Booking approvals' })).not.toBeInTheDocument()
  expect(fetchApi.mock.calls.some(([url]) => String(url).includes('/manager/bookings'))).toBe(false)
})

test('a confirmed approval blocks repeated input and refreshes the queue after success', async () => {
  let finish!: (response: Response) => void
  decisionResponse = () => new Promise(resolve => { finish = resolve })
  await signIn(credentials)
  renderApprovals()

  fireEvent.click(await screen.findByRole('button', { name: 'Approve' }))
  expect(fetchApi.mock.calls.some(([url]) => String(url).endsWith('/decision'))).toBe(false)
  fireEvent.change(screen.getByLabelText('Reason (optional)'), { target: { value: 'Team meeting' } })
  fireEvent.click(screen.getByRole('button', { name: 'Confirm approve' }))
  const submitting = await screen.findByRole('button', { name: 'Submitting...' })
  expect(submitting).toBeDisabled()
  await waitFor(() => expect(finish).toBeTypeOf('function'))
  pending = []
  finish(Response.json({ ...item.booking, status: 2 }))

  expect(await screen.findByText('Booking approved.')).toBeVisible()
  expect(await screen.findByText('No pending approval requests')).toBeVisible()
  const requests = fetchApi.mock.calls.filter(([url]) => String(url).endsWith('/decision'))
  expect(requests).toHaveLength(1)
  expect(JSON.parse(String(requests[0][1]?.body))).toEqual({ decision: 1, reason: 'Team meeting' })
})

test('an already-processed request shows the API conflict and disappears after refresh', async () => {
  decisionResponse = async () => {
    pending = []
    return Response.json({ title: 'Only pending bookings that have not started can be decided.' }, { status: 409 })
  }
  await signIn(credentials)
  renderApprovals()
  fireEvent.click(await screen.findByRole('button', { name: 'Reject' }))
  fireEvent.click(screen.getByRole('button', { name: 'Confirm reject' }))

  expect(await screen.findByRole('alert')).toHaveTextContent('Only pending bookings that have not started can be decided.')
  expect(await screen.findByText('No pending approval requests')).toBeVisible()
})
