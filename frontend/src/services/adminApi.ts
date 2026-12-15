import { authenticatedRequest } from '../auth/session'
import type { Role } from '../types/auth'
import type { Booking, CatalogItem, Page, Resource, ResourceType } from '../types/bookings'

export interface Office extends CatalogItem { location: string }
export interface Floor { id: string; officeId: string; floorNumber: number }
export interface AdminResource extends Resource { isActive: boolean }
export interface AdminUser { id: string; fullName: string; email: string | null; teamId: string | null; roles: Role[] }
export interface Team extends CatalogItem { managerId: string | null; managerFullName: string | null }
export interface PolicySettings {
  maximumRoomBookingDurationInMinutes: number
  maximumDeskBookingDurationInMinutes: number
  maximumDaysAheadToBook: number
  maximumActiveBookings: number
  approvalCapacityThreshold: number
}
export interface UtilizationRow {
  officeId: string
  officeName: string
  type: ResourceType
  availableMinutes: number
  bookedMinutes: number
}
export interface ResourceRanking {
  resourceId: string
  resourceName: string
  officeName: string
  type: ResourceType
  bookingCount: number
}

interface UpcomingBooking extends Pick<Booking, 'id' | 'resourceName' | 'startTimeUtc' | 'endTimeUtc' | 'status'> {
  employeeName: string
  resourceType: ResourceType
  officeName: string
  floorNumber: number
}

interface AdminLists {
  offices: Office
  floors: Floor
  resources: AdminResource
  amenities: CatalogItem
  users: AdminUser
  teams: Team
  'admin/bookings/upcoming': UpcomingBooking
  'admin/reports/utilization': UtilizationRow
  'admin/reports/most-booked-resources': ResourceRanking
}

type ListFilters = Record<string, string | number | boolean | undefined>

export function getAdminPage<K extends keyof AdminLists>(path: K, filters: ListFilters = {}, signal?: AbortSignal) {
  const params = new URLSearchParams()
  for (const [name, value] of Object.entries(filters)) {
    if (value !== undefined && value !== '') params.set(name, String(value))
  }
  return authenticatedRequest<Page<AdminLists[K]>>(`${path}?${params}`, { signal })
}

export async function getAdminItems<K extends keyof AdminLists>(path: K, filters: ListFilters, signal?: AbortSignal) {
  const items: AdminLists[K][] = []
  for (let page = 1; ; page++) {
    const result = await getAdminPage(path, { ...filters, page, pageSize: 100 }, signal)
    items.push(...result.items)
    if (!result.items.length || page * result.pageSize >= result.totalCount) return items
  }
}

export function saveAdminRecord(path: 'offices' | 'floors' | 'amenities' | 'resources', id: string | undefined, body: object) {
  return authenticatedRequest<unknown>(id ? `${path}/${encodeURIComponent(id)}` : path, { method: id ? 'PUT' : 'POST', body })
}

export const deleteAdminRecord = (path: 'offices' | 'floors' | 'resources' | 'amenities', id: string) =>
  authenticatedRequest<void>(`${path}/${encodeURIComponent(id)}`, { method: 'DELETE' })

export const setResourceActive = (id: string, isActive: boolean) =>
  authenticatedRequest<void>(`resources/${encodeURIComponent(id)}/status`, { method: 'PATCH', body: { isActive } })

export const setUserRole = (id: string, role: Role) =>
  authenticatedRequest<void>(`users/${encodeURIComponent(id)}/role`, { method: 'PUT', body: { role } })

export const setUserTeam = (id: string, teamId: string | null) =>
  authenticatedRequest<void>(`users/${encodeURIComponent(id)}/team`, { method: 'PUT', body: { teamId } })

export const updateUserProfile = (id: string, profile: { fullName: string; email: string }) =>
  authenticatedRequest<void>(`users/${encodeURIComponent(id)}/profile`, { method: 'PUT', body: profile })

export const deleteUser = (id: string) =>
  authenticatedRequest<void>(`users/${encodeURIComponent(id)}`, { method: 'DELETE' })

export const setTeamManager = (id: string, managerId: string | null) =>
  authenticatedRequest<void>(`teams/${encodeURIComponent(id)}/manager`, { method: 'PUT', body: { managerId } })

export const deleteTeam = (id: string) =>
  authenticatedRequest<void>(`teams/${encodeURIComponent(id)}`, { method: 'DELETE' })

export const getPolicy = (signal?: AbortSignal) => authenticatedRequest<PolicySettings>('booking-policy', { signal })

export const savePolicy = (body: PolicySettings) =>
  authenticatedRequest<PolicySettings>('booking-policy', { method: 'PUT', body })

export const createAdminUser = (body: { fullName: string; email: string; password: string }) =>
  authenticatedRequest<void>('users', { method: 'POST', body })

export const createTeam = (name: string) => authenticatedRequest<Team>('teams', { method: 'POST', body: { name } })
