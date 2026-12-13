export const bookingStatuses = {
  1: 'Pending', 2: 'Approved', 3: 'Rejected', 4: 'Cancelled', 5: 'Completed',
} as const

export type BookingStatus = keyof typeof bookingStatuses
export type ResourceType = 1 | 2

export interface Page<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
}

export interface CatalogItem {
  id: string
  name: string
}

export interface Resource extends CatalogItem {
  type: ResourceType
  capacity: number
  officeId: string
  floorId: string
  amenities: CatalogItem[]
}

export interface AvailabilitySlot {
  startTimeUtc: string
  endTimeUtc: string
  isAvailable: boolean
}

export interface ResourceAvailability {
  resource: Resource
  slots: AvailabilitySlot[]
}

export interface Booking {
  id: string
  resourceId: string
  resourceName: string
  startTimeUtc: string
  endTimeUtc: string
  status: BookingStatus
  recurrenceId?: string | null
}

export interface SaveBooking {
  resourceId: string
  startTimeUtc: string
  endTimeUtc: string
}

export interface RecurringBookingResult {
  recurrenceId: string | null
  occurrences: {
    number: number
    startTimeUtc: string
    endTimeUtc: string
    booking: Booking | null
    error: string | null
    message: string | null
  }[]
}

export interface AuditEntry {
  id: string
  action: string
  changedByUserId: string
  changedAtUtc: string
  previousValues: string | null
  newValues: string | null
}

export interface Notification {
  id: string
  bookingId: string | null
  message: string
  isRead: boolean
  createdAtUtc: string
}
