import { z } from 'zod'

const apiBaseUrl = (import.meta.env.VITE_API_URL || 'https://localhost:7093').replace(/\/+$/, '')

const problemDetails = z.object({
  title: z.string().optional(),
  detail: z.string().optional(),
  errors: z.record(z.string(), z.array(z.string())).optional(),
})

export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
    public readonly fieldErrors: Record<string, string[]> = {},
  ) {
    super(message)
    this.name = 'ApiError'
  }
}

interface ApiRequest extends Omit<RequestInit, 'body'> {
  body?: unknown
}

export async function apiRequest<T>(path: string, options: ApiRequest = {}, accessToken?: string): Promise<T> {
  const { body, ...request } = options
  const headers = new Headers(request.headers)
  headers.set('Accept', 'application/json, application/problem+json')
  if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`)
  if (body !== undefined) headers.set('Content-Type', 'application/json')

  let response: Response
  try {
    response = await fetch(`${apiBaseUrl}/api/v1/${path}`, {
      credentials: 'omit',
      ...request,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    })
  } catch (error) {
    if (request.signal?.aborted) throw error
    throw new ApiError(0, 'The workspace service is unreachable. Check your connection and try again.')
  }

  if (!response.ok) {
    const problem = problemDetails.safeParse(await response.json().catch(() => null))
    let defaultMessage = 'The request could not be completed. Please try again.'
    if (response.status === 401) defaultMessage = 'Please sign in to continue.'
    else if (response.status === 403) defaultMessage = 'You do not have permission to do that.'
    const details = problem.success && response.status < 500 ? problem.data : undefined
    throw new ApiError(response.status, details?.detail || details?.title || defaultMessage, details?.errors)
  }

  if (response.status === 204 || !response.headers.get('content-type')?.includes('application/json')) {
    return undefined as T
  }

  return response.json() as Promise<T>
}

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const validationMessages = Object.values(error.fieldErrors).flat()
    return validationMessages.length ? validationMessages.join(' ') : error.message
  }
  return 'Something went wrong. Please try again.'
}

export type { ApiRequest }
