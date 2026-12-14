import { authenticatedRequest } from '../auth/session'
import type {
  AuditEntry, AvailabilitySlot, Booking, BookingStatus, CatalogItem, Notification, Page,
  RecurringBookingResult, Resource, ResourceAvailability, SaveBooking,
} from '../types/bookings'

export interface AvailabilityFilters {
  officeId: string
  resourceId?: string
  startTimeUtc: string
  endTimeUtc: string
  type: string
  minimumCapacity: string
  amenityIds: string[]
}

export interface BookingListFilters {
  history?: boolean
  page?: number
  pageSize?: number
  status?: BookingStatus
}

export function getBookings(filters: BookingListFilters = {}, signal?: AbortSignal) {
  const params = new URLSearchParams({
    page: String(filters.page ?? 1),
    pageSize: String(filters.pageSize ?? 20),
  })
  if (filters.status) params.set('status', String(filters.status))
  return authenticatedRequest<Page<Booking>>(`bookings${filters.history ? '/history' : ''}?${params}`, { signal })
}

export async function getUpcomingBookings(signal?: AbortSignal) {
  const bookings: Booking[] = []
  const now = Date.now()
  for (let page = 1; ; page++) {
    const result = await getBookings({ page, pageSize: 100 }, signal)
    bookings.push(...result.items.filter(booking => Date.parse(booking.startTimeUtc) > now))
    if (!result.items.length || page * result.pageSize >= result.totalCount) return bookings
  }
}

export async function getCalendarBookings(signal?: AbortSignal) {
  const bookings = new Map<string, Booking>()
  for (const history of [false, true]) {
    for (let page = 1; ; page++) {
      const result = await getBookings({ history, page, pageSize: 100 }, signal)
      for (const booking of result.items) bookings.set(booking.id, booking)
      if (!result.items.length || page * result.pageSize >= result.totalCount) break
    }
  }
  return [...bookings.values()].sort((first, second) => Date.parse(first.startTimeUtc) - Date.parse(second.startTimeUtc))
}

export const getBooking = (id: string, signal?: AbortSignal) =>
  authenticatedRequest<Booking>(`bookings/${encodeURIComponent(id)}`, { signal })

export const getAudit = (id: string, page: number, signal?: AbortSignal) =>
  authenticatedRequest<Page<AuditEntry>>(`bookings/${encodeURIComponent(id)}/audit?page=${page}`, { signal })

export const createBooking = (body: SaveBooking) =>
  authenticatedRequest<Booking>('bookings', { method: 'POST', body })

export const updateBooking = (id: string, body: SaveBooking) =>
  authenticatedRequest<Booking>(`bookings/${encodeURIComponent(id)}`, { method: 'PUT', body })

export const cancelBooking = (id: string) =>
  authenticatedRequest<Booking>(`bookings/${encodeURIComponent(id)}/cancel`, { method: 'POST' })

export const createRecurring = (body: SaveBooking & { occurrenceCount: number }) =>
  authenticatedRequest<RecurringBookingResult>('bookings/recurring', { method: 'POST', body })

export async function getCatalog<T = CatalogItem>(path: 'offices' | 'amenities' | 'floors' | 'resources?isActive=true' | 'resources?isActive=true&type=1' | 'resources?isActive=true&type=2',
  signal?: AbortSignal): Promise<T[]> {
  const items: T[] = []
  const separator = path.includes('?') ? '&' : '?'
  for (let page = 1; ; page++) {
    const result = await authenticatedRequest<Page<T>>(`${path}${separator}page=${page}&pageSize=100`, { signal })
    items.push(...result.items)
    if (!result.items.length || page * result.pageSize >= result.totalCount) return items
  }
}

export const getResource = (id: string, signal?: AbortSignal) =>
  authenticatedRequest<Resource>(`resources/${encodeURIComponent(id)}`, { signal })

export async function getAvailability(filters: AvailabilityFilters, signal?: AbortSignal) {
  const results = new Map<string, ResourceAvailability>()
  const searchEnd = Date.parse(filters.endTimeUtc)
  let start = new Date(filters.startTimeUtc)
  while (start.getTime() < searchEnd) {
    const startIso = start.toISOString()
    const nextMidnight = new Date(start.getTime())
    nextMidnight.setUTCHours(24, 0, 0, 0)
    const endsAtMidnight = nextMidnight.getTime() <= searchEnd
    const params = new URLSearchParams({
      dateUtc: startIso.slice(0, 10),
      startTimeUtc: startIso.slice(11, -1),
      endTimeUtc: endsAtMidnight ? '23:59:59.9999999' : filters.endTimeUtc.slice(11, -1),
    })
    for (const key of ['officeId', 'type', 'minimumCapacity'] as const) {
      if (filters[key]) params.set(key, filters[key])
    }
    for (const amenityId of filters.amenityIds) params.append('amenityIds', amenityId)
    const dayResults = await authenticatedRequest<ResourceAvailability[]>(`availability?${params}`, { signal })
    for (const result of dayResults) {
      if (filters.resourceId && result.resource.id !== filters.resourceId) continue
      const slots = results.get(result.resource.id)?.slots ?? []
      result.slots.forEach((slot, index) => {
        // The API accepts one UTC date and has no 24:00 value.
        const interval: AvailabilitySlot = endsAtMidnight && index === result.slots.length - 1
          ? { ...slot, endTimeUtc: nextMidnight.toISOString() } : slot
        const latest = slots.at(-1)
        if (latest && latest.isAvailable === interval.isAvailable &&
          Date.parse(latest.endTimeUtc) === Date.parse(interval.startTimeUtc)) {
          latest.endTimeUtc = interval.endTimeUtc
        } else {
          slots.push({ ...interval })
        }
      })
      results.set(result.resource.id, { resource: result.resource, slots })
    }
    start = nextMidnight
  }
  return [...results.values()]
}

export function getNotifications(page: number, unreadOnly: boolean, signal?: AbortSignal) {
  return authenticatedRequest<Page<Notification>>(`notifications?page=${page}${unreadOnly ? '&isRead=false' : ''}`, { signal })
}

export const markNotificationRead = (id: string) =>
  authenticatedRequest<void>(`notifications/${encodeURIComponent(id)}/read`, { method: 'PATCH' })
