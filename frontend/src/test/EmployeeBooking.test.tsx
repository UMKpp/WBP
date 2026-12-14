import { fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { App } from '../App'
import { signIn, signOut } from '../auth/session'
import { localDateTimeInput } from '../services/bookingDates'
import { getAvailability } from '../services/bookingApi'
import type { Resource } from '../types/bookings'

const fetchApi = vi.fn<typeof fetch>()
const credentials = { email: 'employee@wbp.example', password: 'Workspace1!' }
const resource: Resource = {
  id: 'desk-id', name: 'Window Desk', type: 2, capacity: 1,
  officeId: 'office-id', floorId: 'floor-id', amenities: [],
}
const tomorrow = new Date()
tomorrow.setDate(tomorrow.getDate() + 1)
tomorrow.setHours(9, 0, 0, 0)
const finish = new Date(tomorrow.getTime() + 3600_000)
const bookingPath = `/bookings/new?${new URLSearchParams({
  resourceId: resource.id, start: tomorrow.toISOString(), end: finish.toISOString(),
})}`

function json(value: unknown, status = 200) {
  return new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
}

let bookingResponse: () => Response
let availabilityResponse: (url: URL) => Response

beforeEach(async () => {
  bookingResponse = () => json({ title: 'The resource is already booked during the requested period.' }, 409)
  availabilityResponse = () => json([])
  fetchApi.mockReset()
  fetchApi.mockImplementation(async input => {
    const url = new URL(String(input))
    if (url.pathname.endsWith('/auth/login')) {
      const token = btoa(JSON.stringify({ sub: 'test', role: 'Manager', exp: Date.now() / 1000 + 900 }))
      return json({ accessToken: `header.${token}.signature`, expiresInSeconds: 900 })
    }
    if (url.pathname.endsWith('/auth/logout')) return new Response(null, { status: 204 })
    if (url.pathname.endsWith('/resources/desk-id')) return json(resource)
    if (url.pathname.endsWith('/availability')) return availabilityResponse(url)
    if (url.pathname.endsWith('/bookings') || url.pathname.endsWith('/bookings/recurring')) return bookingResponse()
    throw new Error(`Unexpected request ${url.pathname}`)
  })
  vi.stubGlobal('fetch', fetchApi)
  await signIn(credentials)
})

afterEach(async () => {
  await signOut()
  vi.unstubAllGlobals()
})

test('a manager can use the employee booking form, which validates the range and displays backend conflicts', async () => {
  render(<MemoryRouter initialEntries={[bookingPath]}><App /></MemoryRouter>)
  expect(await screen.findByRole('heading', { name: 'Book a workspace' })).toBeVisible()
  const end = screen.getByLabelText('End date and time')
  fireEvent.change(end, { target: { value: localDateTimeInput(tomorrow) } })
  fireEvent.click(screen.getByRole('button', { name: 'Confirm booking' }))
  expect(await screen.findByText('End time must be after start time.')).toBeVisible()
  expect(fetchApi.mock.calls.some(([input]) => String(input).endsWith('/bookings'))).toBe(false)

  fireEvent.change(end, { target: { value: localDateTimeInput(finish) } })
  fireEvent.click(screen.getByRole('button', { name: 'Confirm booking' }))
  expect(await screen.findByRole('alert')).toHaveTextContent('The resource is already booked during the requested period.')
  const request = fetchApi.mock.calls.find(([input]) => String(input).endsWith('/bookings'))
  expect(JSON.parse(String(request?.[1]?.body))).toEqual({
    resourceId: resource.id, startTimeUtc: tomorrow.toISOString(), endTimeUtc: finish.toISOString(),
  })
})

test('a recurring submission shows the booked and conflicting occurrences separately', async () => {
  bookingResponse = () => json({
    recurrenceId: 'series-id',
    occurrences: [
      { number: 1, startTimeUtc: tomorrow.toISOString(), endTimeUtc: finish.toISOString(),
        booking: { id: 'booking-id', status: 1 }, error: null, message: null },
      { number: 2, startTimeUtc: tomorrow.toISOString(), endTimeUtc: finish.toISOString(),
        booking: null, error: 'Conflict', message: 'This slot is booked.' },
    ],
  })
  render(<MemoryRouter initialEntries={[bookingPath]}><App /></MemoryRouter>)
  fireEvent.click(await screen.findByRole('radio', { name: 'Repeat weekly' }))
  fireEvent.change(screen.getByLabelText('Number of weeks'), { target: { value: '2' } })
  fireEvent.click(screen.getByRole('button', { name: 'Confirm booking' }))

  expect(await screen.findByRole('heading', { name: 'Recurring booking results' })).toBeVisible()
  expect(screen.getByText('1 of 2 occurrences booked.')).toBeVisible()
  expect(screen.getByText('Pending')).toBeVisible()
  expect(screen.getByText('This slot is booked.')).toBeVisible()
})

test('availability crossing UTC midnight sends two date queries and joins adjacent free slots', async () => {
  availabilityResponse = url => url.searchParams.get('dateUtc') === '2027-01-01'
    ? json([{ resource, slots: [{ startTimeUtc: '2027-01-01T23:00:00Z', endTimeUtc: '2027-01-01T23:59:59.9999999Z', isAvailable: true }] }])
    : json([{ resource, slots: [{ startTimeUtc: '2027-01-02T00:00:00Z', endTimeUtc: '2027-01-02T02:00:00Z', isAvailable: true }] }])

  const result = await getAvailability({ officeId: 'office-id', type: '2', minimumCapacity: '1', amenityIds: ['monitor'],
    startTimeUtc: '2027-01-01T23:00:00.000Z', endTimeUtc: '2027-01-02T02:00:00.000Z' })

  const requests = fetchApi.mock.calls.map(([input]) => new URL(String(input))).filter(url => url.pathname.endsWith('/availability'))
  expect(requests.map(url => url.searchParams.get('dateUtc'))).toEqual(['2027-01-01', '2027-01-02'])
  expect(requests.every(url => url.searchParams.get('amenityIds') === 'monitor')).toBe(true)
  expect(result[0].slots).toEqual([{ startTimeUtc: '2027-01-01T23:00:00Z', endTimeUtc: '2027-01-02T02:00:00Z', isAvailable: true }])
})
