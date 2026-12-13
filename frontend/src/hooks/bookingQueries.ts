import type { QueryClient } from '@tanstack/react-query'

export function invalidateBookingViews(queryClient: QueryClient) {
  void queryClient.invalidateQueries({ queryKey: ['bookings'] })
  void queryClient.invalidateQueries({ queryKey: ['team-bookings'] })
  void queryClient.invalidateQueries({ queryKey: ['availability'] })
  void queryClient.invalidateQueries({ queryKey: ['notifications'] })
}
