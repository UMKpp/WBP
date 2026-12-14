import { fireEvent, render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { App } from '../App'
import { signIn, signOut } from '../auth/session'

const fetchApi = vi.fn<typeof fetch>()
const credentials = { email: 'admin@wbp.example', password: 'Workspace1!' }
const office = { id: 'office-id', name: 'Colombo' }
const floor = { id: 'floor-id', officeId: office.id, floorNumber: 1 }
const admin = { id: 'admin-id', fullName: 'Demo Administrator', email: credentials.email, roles: ['Admin'], teamId: null }
let role: 'Admin' | 'Manager'

const pageResponse = (items: unknown[]) => Response.json({ items, page: 1, pageSize: 20, totalCount: items.length })

beforeEach(() => {
  role = 'Admin'
  fetchApi.mockReset()
  fetchApi.mockImplementation(async (input, options) => {
    const path = new URL(String(input)).pathname
    if (path.endsWith('/auth/login')) {
      const payload = btoa(JSON.stringify({ sub: admin.id, role, exp: Date.now() / 1000 + 900 }))
      return Response.json({ accessToken: `header.${payload}.signature`, expiresInSeconds: 900 })
    }
    if (path.endsWith('/auth/logout')) return new Response(null, { status: 204 })
    if (path.endsWith('/offices')) return pageResponse([office])
    if (path.endsWith('/floors')) return pageResponse([floor])
    if (path.endsWith('/amenities') || path.endsWith('/teams')) return pageResponse([])
    if (path.endsWith('/resources')) return options?.method === 'POST' ? new Response(null, { status: 201 }) : pageResponse([])
    if (path.endsWith('/utilization')) return pageResponse([
      { officeId: 'a', officeName: 'Colombo', type: 1, availableMinutes: 100, bookedMinutes: 50 },
      { officeId: 'a', officeName: 'Colombo', type: 2, availableMinutes: 900, bookedMinutes: 90 },
      { officeId: 'b', officeName: 'Kandy', type: 1, availableMinutes: 900, bookedMinutes: 0 },
    ])
    if (path.endsWith('/most-booked-resources')) return pageResponse([])
    if (path.endsWith('/users')) return pageResponse([admin])
    if (path.endsWith('/role')) return Response.json({ title: 'The last administrator cannot be removed.' }, { status: 409 })
    throw new Error(`Unexpected request to ${path}`)
  })
  vi.stubGlobal('fetch', fetchApi)
})

afterEach(async () => {
  await signOut()
  vi.unstubAllGlobals()
})

async function open(path: string) {
  await signIn(credentials)
  render(<MemoryRouter initialEntries={[path]}><App /></MemoryRouter>)
}

test('a manager cannot open Admin resources or see Admin navigation', async () => {
  role = 'Manager'
  await open('/admin/resources')

  expect(await screen.findByRole('heading', { name: 'Access denied' })).toBeVisible()
  expect(screen.queryByRole('link', { name: 'Administration' })).not.toBeInTheDocument()
  expect(fetchApi.mock.calls.some(([url]) => String(url).includes('/resources'))).toBe(false)
})

test('resource form rejects missing fields and sends numeric capacity and type when corrected', async () => {
  await open('/admin/resources')
  fireEvent.click(await screen.findByRole('button', { name: 'Add resource' }))
  const form = within((await screen.findByLabelText('Resource name')).closest('form')!)
  fireEvent.change(form.getByLabelText('Capacity'), { target: { value: '0' } })
  fireEvent.click(form.getByRole('button', { name: 'Save resource' }))
  expect(await screen.findByText('Enter a resource name.')).toBeVisible()
  expect(screen.getByText('Enter a whole number of at least 1.')).toBeVisible()
  expect(form.getByLabelText('Floor')).toHaveValue(floor.id)
  expect(form.queryByRole('option', { name: 'Choose a floor' })).not.toBeInTheDocument()
  expect(fetchApi.mock.calls.some(([, init]) => init?.method === 'POST' && String(init.body).includes('floorId'))).toBe(false)

  fireEvent.change(form.getByLabelText('Resource name'), { target: { value: 'Project Room' } })
  fireEvent.change(form.getByLabelText('Capacity'), { target: { value: '12' } })
  fireEvent.click(form.getByRole('button', { name: 'Save resource' }))

  expect(await screen.findByText('Resource saved.')).toBeVisible()
  const request = fetchApi.mock.calls.find(([url, init]) => String(url).endsWith('/resources') && init?.method === 'POST')
  expect(JSON.parse(String(request?.[1]?.body))).toEqual({
    name: 'Project Room', type: 1, capacity: 12, floorId: floor.id, amenityIds: [], isActive: true,
  })
})

test('role changes require confirmation and show the backend last-admin restriction', async () => {
  await open('/admin/users')
  fireEvent.click(await screen.findByRole('button', { name: 'Manage Demo Administrator' }))
  fireEvent.change(screen.getByLabelText('New role'), { target: { value: 'Employee' } })
  fireEvent.click(screen.getByRole('button', { name: 'Review role change' }))
  expect(fetchApi.mock.calls.some(([url]) => String(url).endsWith('/role'))).toBe(false)
  fireEvent.click(screen.getByRole('button', { name: 'Confirm role change' }))

  expect(await screen.findByRole('alert')).toHaveTextContent('The last administrator cannot be removed.')
})

test('report totals use booked minutes divided by available minutes for each group', async () => {
  await open('/admin/reports')

  expect(await screen.findByText('14.00%')).toBeVisible()
  expect(screen.getByText('5.00%')).toBeVisible()
  expect(screen.getByText('10.00%')).toBeVisible()
  expect(screen.getByText('No confirmed bookings in this period')).toBeVisible()
})
