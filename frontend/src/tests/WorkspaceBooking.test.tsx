import '@testing-library/jest-dom/vitest'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import type { ReactNode } from 'react'
import { MemoryRouter } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { getPolicy } from '../services/adminApi'
import { ApiError } from '../services/apiClient'
import { createBooking, createRecurring, getAvailability, getCatalog, getResource } from '../services/bookingApi'
import type { Resource } from '../types/bookings'
import { AvailabilityPage } from '../pages/AvailabilityPage'
import { NewBookingPage } from '../pages/BookingFormPage'

vi.mock('../services/adminApi', () => ({ getPolicy: vi.fn() }))
vi.mock('../services/bookingApi', () => ({
  createBooking: vi.fn(), createRecurring: vi.fn(), getAvailability: vi.fn(), getCatalog: vi.fn(), getResource: vi.fn(),
}))

const colomboRoom: Resource = {
  id: 'jupiter', name: 'Jupiter', officeId: 'colombo', floorId: 'floor-one', capacity: 8, type: 1, amenities: [],
}
const desk: Resource = {
  ...colomboRoom, id: 'desk-01', name: 'COL1F01', capacity: 1, type: 2,
}

const startTimeUtc = new Date('2030-01-02T09:00').toISOString()
const endTimeUtc = new Date('2030-01-02T10:00').toISOString()

function renderPage(page: ReactNode, path: string) {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: 0 } } })
  render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[path]}>{page}</MemoryRouter>
    </QueryClientProvider>,
  )
}

function renderNewBooking() {
  const query = new URLSearchParams({ resourceId: desk.id, start: startTimeUtc, end: endTimeUtc })
  renderPage(<NewBookingPage />, `/bookings/new?${query}`)
}

beforeEach(() => {
  vi.resetAllMocks()
  vi.spyOn(Date, 'now').mockReturnValue(new Date('2030-01-01T08:00').getTime())
  vi.mocked(getPolicy).mockResolvedValue({
    maximumRoomBookingDurationInMinutes: 240, maximumDeskBookingDurationInMinutes: 480,
    maximumDaysAheadToBook: 30, maximumActiveBookings: 5, approvalCapacityThreshold: 10,
    maximumWeeklyRecurrenceOccurrences: 4,
  })
  vi.mocked(getResource).mockResolvedValue(desk)
  const catalog = {
    offices: [{ id: 'colombo', name: 'Colombo' }, { id: 'kandy', name: 'Kandy' }],
    amenities: [],
    floors: [{ id: 'floor-one', floorNumber: 1 }],
    'resources?isActive=true': [],
    'resources?isActive=true&type=1': [
      colomboRoom, { ...colomboRoom, id: 'small', name: 'Small room', capacity: 4 },
      { ...colomboRoom, id: 'kandy-room', name: 'Kandy room', officeId: 'kandy' },
    ],
  }
  vi.mocked(getCatalog).mockImplementation(async path => catalog[path])
})

afterEach(() => {
  cleanup()
  vi.restoreAllMocks()
})

describe('Availability search', () => {
  it('filters rooms by office and capacity and only offers booking links for available slots', async () => {
    vi.mocked(getAvailability).mockResolvedValue([{
      resource: colomboRoom,
      slots: [
        { startTimeUtc, endTimeUtc, isAvailable: true },
        { startTimeUtc: endTimeUtc, endTimeUtc: new Date('2030-01-02T11:00').toISOString(), isAvailable: false },
      ],
    }])
    renderPage(<AvailabilityPage />, '/availability')
    await screen.findByRole('option', { name: 'Colombo' })
    expect(screen.queryByLabelText('Minimum capacity')).not.toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Office'), { target: { value: 'colombo' } })
    fireEvent.change(screen.getByLabelText('Resource type'), { target: { value: '1' } })
    const capacity = screen.getByLabelText('Minimum capacity')
    await waitFor(() => expect(capacity).toBeEnabled())
    fireEvent.change(capacity, { target: { value: '8' } })
    const room = screen.getByLabelText('Room name')
    expect(within(room).getAllByRole('option').filter(option => option.textContent?.trim()))
      .toEqual([within(room).getByRole('option', { name: 'Jupiter - 8 people' })])
    fireEvent.change(room, { target: { value: colomboRoom.id } })
    fireEvent.change(screen.getByLabelText('Date'), { target: { value: '2030-01-02' } })
    fireEvent.click(screen.getByRole('button', { name: 'Search availability' }))

    const results = await screen.findByRole('region', { name: 'Availability results' })
    expect(getAvailability).toHaveBeenCalledWith(expect.objectContaining({
      officeId: 'colombo', type: '1', minimumCapacity: '8', resourceId: colomboRoom.id, startTimeUtc,
    }), expect.any(AbortSignal))
    const slots = within(results).getAllByRole('listitem')
    expect(within(slots[0]).getByRole('link', { name: 'Book Jupiter' })).toHaveAttribute('href',
      expect.stringContaining('resourceId=jupiter'))
    expect(slots[1]).toHaveTextContent('Unavailable')
    expect(within(slots[1]).queryByRole('link')).not.toBeInTheDocument()

    fireEvent.change(screen.getByLabelText('Resource type'), { target: { value: '2' } })
    expect(screen.queryByLabelText('Minimum capacity')).not.toBeInTheDocument()
    expect(screen.queryByLabelText('Room name')).not.toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Resource type'), { target: { value: '1' } })
    expect(screen.getByLabelText('Minimum capacity')).toHaveValue('')
    expect(screen.getByLabelText('Room name')).toHaveValue('')
  })

  it('shows loading, reports a search error, then shows an empty result after retrying', async () => {
    let failSearch!: (error: ApiError) => void
    const availability = new Promise<never>((_, reject) => { failSearch = reject })
    vi.mocked(getAvailability).mockReturnValueOnce(availability).mockResolvedValueOnce([])
    renderPage(<AvailabilityPage />, '/availability')
    const search = await screen.findByRole('button', { name: 'Search availability' })
    await waitFor(() => expect(search).toBeEnabled())
    fireEvent.change(screen.getByLabelText('Resource type'), { target: { value: '2' } })
    fireEvent.change(screen.getByLabelText('Date'), { target: { value: '2030-01-02' } })
    fireEvent.click(search)

    expect(await screen.findByText('Checking availability...')).toBeVisible()
    failSearch(new ApiError(503, 'Availability is temporarily unavailable.'))
    expect(await screen.findByRole('alert')).toHaveTextContent('Availability is temporarily unavailable.')
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(await screen.findByRole('heading', { name: 'No matching resources' })).toBeVisible()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })
})

describe('Booking form', () => {
  it('blocks a duration above policy and displays a booking conflict for a valid request', async () => {
    vi.mocked(createBooking).mockRejectedValueOnce(new ApiError(409, 'The resource is already booked.'))
    renderNewBooking()
    const submit = await screen.findByRole('button', { name: 'Confirm booking' })
    const end = screen.getByLabelText('End date and time')
    fireEvent.change(end, { target: { value: '2030-01-02T18:00' } })
    fireEvent.click(submit)

    expect(await screen.findByText('This workspace can be booked for at most 480 minutes.')).toBeVisible()
    expect(createBooking).not.toHaveBeenCalled()

    fireEvent.change(end, { target: { value: '2030-01-02T10:00' } })
    fireEvent.click(submit)
    expect(await screen.findByRole('alert')).toHaveTextContent('The resource is already booked.')
    expect(createBooking).toHaveBeenCalledExactlyOnceWith({ resourceId: desk.id, startTimeUtc, endTimeUtc })
  })

  it('submits the selected number of weeks and shows each occurrence outcome', async () => {
    const booking = { id: 'first-booking', resourceId: desk.id, resourceName: desk.name, startTimeUtc, endTimeUtc, status: 2 } as const
    vi.mocked(createRecurring).mockResolvedValue({
      recurrenceId: 'series',
      occurrences: [
        { number: 1, startTimeUtc, endTimeUtc, booking, error: null, message: null },
        {
          number: 2, startTimeUtc: new Date('2030-01-09T09:00').toISOString(),
          endTimeUtc: new Date('2030-01-09T10:00').toISOString(), booking: null, error: 'Conflict', message: null,
        },
      ],
    })
    renderNewBooking()
    expect(await screen.findByRole('radio', { name: 'One-time booking' })).toBeChecked()
    fireEvent.click(screen.getByRole('radio', { name: 'Repeat weekly' }))
    fireEvent.change(screen.getByLabelText('Number of weeks'), { target: { value: '2' } })
    fireEvent.click(screen.getByRole('button', { name: 'Confirm booking' }))

    const table = await screen.findByRole('table', { name: 'Results for each weekly occurrence' })
    expect(createRecurring).toHaveBeenCalledExactlyOnceWith({ resourceId: desk.id, startTimeUtc, endTimeUtc, occurrenceCount: 2 })
    expect(within(table).getByText('Booked')).toBeVisible()
    expect(within(table).getByText('A booking conflict prevented this occurrence.')).toBeVisible()
    expect(screen.getByRole('status')).toHaveTextContent(/1 confirmed.*1 not booked/)
  })
})

