import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

const fetchResponse = vi.fn<typeof fetch>()

function accessTokenResponse(role: string) {
  const claims = btoa(JSON.stringify({
    sub: 'test-user', name: 'Test User', role, exp: Math.floor(Date.now() / 1000) + 900,
  }))
  return { accessToken: `header.${claims}.signature`, expiresInSeconds: 900 }
}

beforeEach(() => {
  vi.resetModules()
  vi.useFakeTimers()
  fetchResponse.mockReset()
  vi.stubGlobal('fetch', fetchResponse)
  vi.stubGlobal('BroadcastChannel', undefined)
})

afterEach(() => {
  vi.clearAllTimers()
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('Session handling', () => {
  it.each([
    { refreshStatus: 401, status: 'anonymous' },
    { refreshStatus: 503, status: 'unavailable' },
  ])('sets the session to $status when refresh returns $refreshStatus', async ({ refreshStatus, status }) => {
    fetchResponse.mockResolvedValueOnce(Response.json({}, { status: refreshStatus }))
    const { getAuthState, restoreSession } = await import('../auth/session')

    await restoreSession()

    expect(getAuthState()).toEqual({ status })
  })

  it('restores with the refresh cookie, sends a Bearer token, and clears the session on logout', async () => {
    const token = accessTokenResponse('Employee')
    fetchResponse.mockResolvedValueOnce(Response.json(token))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
    const { authenticatedRequest, getAuthState, restoreSession, signOut } = await import('../auth/session')

    await restoreSession()
    expect(getAuthState()).toMatchObject({ status: 'authenticated', user: { roles: ['Employee'] } })
    await authenticatedRequest('bookings')
    await signOut()

    const [refresh, bookings, logout] = fetchResponse.mock.calls
    for (const [call, endpoint] of [[refresh, 'refresh'], [logout, 'logout']] as const) {
      expect(call[0]).toEqual(expect.stringContaining(`/auth/${endpoint}`))
      expect(call[1]).toMatchObject({ method: 'POST', credentials: 'include' })
      expect(new Headers(call[1]?.headers).get('X-WBP-CSRF')).toBe('1')
    }
    expect(new Headers(bookings[1]?.headers).get('Authorization')).toBe(`Bearer ${token.accessToken}`)
    expect(getAuthState()).toEqual({ status: 'anonymous' })
    await expect(authenticatedRequest('bookings')).rejects.toMatchObject({ status: 401 })
    expect(fetchResponse).toHaveBeenCalledTimes(3)
  })

  it('shares one refresh for simultaneous 401s and leaves a 403 alone', async () => {
    const original = accessTokenResponse('Employee')
    const renewed = accessTokenResponse('Manager')
    fetchResponse.mockResolvedValueOnce(Response.json(original))
      .mockResolvedValueOnce(Response.json({}, { status: 401 }))
      .mockResolvedValueOnce(Response.json({}, { status: 401 }))
      .mockResolvedValueOnce(Response.json(renewed))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json([]))
      .mockResolvedValueOnce(Response.json({}, { status: 403 }))
    const { authenticatedRequest, getAuthState, signIn } = await import('../auth/session')
    await signIn({ email: 'employee@example.test', password: 'Example!123' })

    await expect(Promise.all([authenticatedRequest('bookings'), authenticatedRequest('notifications')]))
      .resolves.toEqual([[], []])
    await expect(authenticatedRequest('users')).rejects.toMatchObject({ status: 403 })

    const refreshCalls = fetchResponse.mock.calls.filter(([url]) => String(url).endsWith('/auth/refresh'))
    expect(refreshCalls).toHaveLength(1)
    for (const [, request] of fetchResponse.mock.calls.slice(4)) {
      expect(new Headers(request?.headers).get('Authorization')).toBe(`Bearer ${renewed.accessToken}`)
    }
    expect(getAuthState()).toMatchObject({ status: 'authenticated', user: { roles: ['Manager'] } })
  })
})
