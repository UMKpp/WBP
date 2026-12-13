import type { QueryClient } from '@tanstack/react-query'

export function refreshAdminData(client: QueryClient) {
  void client.invalidateQueries({ queryKey: ['admin'] })
  void client.invalidateQueries({ queryKey: ['catalog'] })
  void client.invalidateQueries({ queryKey: ['availability'] })
  void client.invalidateQueries({ queryKey: ['team-bookings'] })
}
