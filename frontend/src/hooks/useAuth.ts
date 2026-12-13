import { useSyncExternalStore } from 'react'
import { getAuthState, subscribe } from '../auth/session'

export function useAuth() {
  return useSyncExternalStore(subscribe, getAuthState)
}
