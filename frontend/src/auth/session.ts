import { z } from 'zod'
import { ApiError, apiRequest } from '../services/apiClient'
import type { ApiRequest } from '../services/apiClient'
import type { AccessTokenResponse, ChangePasswordFields, CurrentUser, LoginFields, RegistrationFields } from '../types/auth'

type AuthState =
  | { status: 'checking' | 'anonymous' | 'unavailable' }
  | { status: 'authenticated'; user: CurrentUser }

interface Session {
  accessToken: string
  expiresAt: number
  user: CurrentUser
}

const roles = z.enum(['Employee', 'Manager', 'Admin'])
const tokenClaims = z.object({
  sub: z.string().min(1),
  name: z.string().optional(),
  role: z.union([z.string(), z.array(z.string())]).optional(),
  exp: z.number(),
})

const cookieRequest = {
  method: 'POST',
  credentials: 'include',
  headers: { 'X-WBP-CSRF': '1' },
} as const

let state: AuthState = { status: 'checking' }
let session: Session | null = null
let refreshTimer: number | undefined
let refreshPromise: Promise<Session> | undefined
let cookieQueue: Promise<unknown> = Promise.resolve()
const listeners = new Set<() => void>()
const sessionEvents = typeof window !== 'undefined' && typeof window.BroadcastChannel === 'function'
  ? new BroadcastChannel('wbp-session-events') : null

export function subscribe(listener: () => void) {
  listeners.add(listener)
  return () => { listeners.delete(listener) }
}

export function getAuthState(): AuthState {
  return state
}

function publish(next: AuthState) {
  state = next
  listeners.forEach(listener => listener())
}

function clearSession(status: 'anonymous' | 'unavailable' = 'anonymous') {
  session = null
  window.clearTimeout(refreshTimer)
  publish({ status })
}

async function runWithCookieLock<T>(operation: () => Promise<T>): Promise<T> {
  // The browser lock also serializes refresh-cookie requests from other tabs.
  if (navigator.locks) return await navigator.locks.request('wbp-refresh-cookie', operation)
  const next = cookieQueue.then(operation)
  cookieQueue = next.catch(() => undefined)
  return next
}

function scheduleRefresh(delayMs: number) {
  window.clearTimeout(refreshTimer)
  refreshTimer = window.setTimeout(() => {
    void refreshSession().catch(() => {
      if (session) scheduleRefresh(30_000)
    })
  }, delayMs)
}

function acceptSession(response: AccessTokenResponse): Session {
  try {
    const encoded = response.accessToken.split('.')[1].replace(/-/g, '+').replace(/_/g, '/')
    const payload = Uint8Array.from(atob(encoded), character => character.charCodeAt(0))
    const claims = tokenClaims.parse(JSON.parse(new TextDecoder().decode(payload)))
    const roleClaims = typeof claims.role === 'string' ? [claims.role] : claims.role ?? []
    const userRoles = roleClaims.flatMap(role => {
      const parsed = roles.safeParse(role)
      return parsed.success ? [parsed.data] : []
    })
    const expiresAt = Math.min(claims.exp * 1000, Date.now() + response.expiresInSeconds * 1000)
    if (!userRoles.length || !Number.isFinite(expiresAt) || expiresAt <= Date.now()) throw new Error()
    session = { accessToken: response.accessToken, expiresAt, user: { id: claims.sub, roles: userRoles, fullName: claims.name } }
    publish({ status: 'authenticated', user: session.user })
    scheduleRefresh(Math.max(1000, expiresAt - Date.now() - 30_000))
    return session
  } catch {
    clearSession()
    throw new ApiError(0, 'The workspace service returned an invalid session. Please sign in again.')
  }
}

async function refreshWithLockHeld(): Promise<Session> {
  try {
    return acceptSession(await apiRequest<AccessTokenResponse>('auth/refresh', cookieRequest))
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) clearSession()
    throw error
  }
}

function refreshSession(): Promise<Session> {
  if (!refreshPromise) {
    refreshPromise = runWithCookieLock(refreshWithLockHeld).finally(() => { refreshPromise = undefined })
  }
  return refreshPromise
}

export async function restoreSession() {
  if (state.status !== 'checking' && state.status !== 'unavailable') return
  publish({ status: 'checking' })
  try {
    await refreshSession()
  } catch {
    if (getAuthState().status === 'checking') clearSession('unavailable')
  }
}

export async function signIn(fields: LoginFields) {
  await runWithCookieLock(async () => {
    acceptSession(await apiRequest<AccessTokenResponse>('auth/login', { ...cookieRequest, body: fields }))
    sessionEvents?.postMessage('signed-in')
  })
}

export function register(fields: RegistrationFields) {
  return apiRequest<void>('auth/register', { method: 'POST', body: fields })
}

export function signOut() {
  return runWithCookieLock(async () => {
    await apiRequest<void>('auth/logout', cookieRequest)
    clearSession()
    sessionEvents?.postMessage('signed-out')
  })
}

function signInRequired() {
  return new ApiError(401, 'Your session has ended. Please sign in again.')
}

export async function authenticatedRequest<T>(path: string, request: ApiRequest = {}): Promise<T> {
  const original = session
  if (!original) throw signInRequired()
  const current = original.expiresAt <= Date.now() ? await refreshSession() : original
  if (current.user.id !== original.user.id) throw signInRequired()
  try {
    return await apiRequest<T>(path, request, current.accessToken)
  } catch (error) {
    if (!(error instanceof ApiError) || error.status !== 401 || request.signal?.aborted) throw error
    if (!session) throw signInRequired()
    const renewed = session.accessToken === current.accessToken ? await refreshSession() : session
    if (renewed.user.id !== original.user.id) throw signInRequired()

    try {
      return await apiRequest<T>(path, request, renewed.accessToken)
    } catch (retryError) {
      if (retryError instanceof ApiError && retryError.status === 401 && session?.accessToken === renewed.accessToken) {
        clearSession()
      }
      throw retryError
    }
  }
}

export function changePassword(fields: ChangePasswordFields) {
  const original = session
  return runWithCookieLock(async () => {
    if (!original || !session || session.user.id !== original.user.id) throw signInRequired()
    let current = session
    const request = { ...cookieRequest, body: fields }
    try {
      await apiRequest<void>('auth/change-password', request, current.accessToken)
    } catch (error) {
      if (!(error instanceof ApiError) || error.status !== 401) throw error
      current = await refreshWithLockHeld()
      if (current.user.id !== original.user.id) throw signInRequired()
      try {
        await apiRequest<void>('auth/change-password', request, current.accessToken)
      } catch (retryError) {
        if (retryError instanceof ApiError && retryError.status === 401) clearSession()
        throw retryError
      }
    }
    clearSession()
    sessionEvents?.postMessage('signed-out')
  })
}

sessionEvents?.addEventListener('message', ({ data }) => {
  if (data === 'signed-out') clearSession()
  if (data === 'signed-in') {
    clearSession('unavailable')
    void restoreSession()
  }
})
