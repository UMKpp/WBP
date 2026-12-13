import { authenticatedRequest } from '../auth/session'
import type { Booking, BookingStatus, Page } from '../types/bookings'

export interface TeamBooking {
  booking: Booking
  userId: string
  fullName: string
  teamId: string
}

export type BookingDecision = 1 | 2

export function getTeamBookings(page = 1, status?: BookingStatus, signal?: AbortSignal, pageSize = 20) {
  const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
  if (status) params.set('status', String(status))
  return authenticatedRequest<Page<TeamBooking>>(`manager/bookings?${params}`, { signal })
}

export async function getPlannedTeamBookings(status: 1 | 2, signal?: AbortSignal) {
  const bookings: TeamBooking[] = []
  const now = Date.now()
  for (let page = 1; ; page++) {
    const result = await getTeamBookings(page, status, signal, 100)
    bookings.push(...result.items.filter(item => Date.parse(item.booking.startTimeUtc) > now))
    if (!result.items.length || page * result.pageSize >= result.totalCount) break
  }
  return bookings.sort((first, second) => Date.parse(first.booking.startTimeUtc) - Date.parse(second.booking.startTimeUtc))
}

export function decideBooking(id: string, decision: BookingDecision, reason: string) {
  return authenticatedRequest<Booking>(`manager/bookings/${encodeURIComponent(id)}/decision`, {
    method: 'POST',
    body: { decision, reason: reason.trim() || null },
  })
}
