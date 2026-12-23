import type { AuthResponse, ProblemDetails } from '../types/api'

const API_PREFIX = '/api/v1'
const REFRESH_LOCK = 'itasset-refresh'

export class ApiError extends Error {
  status: number
  title?: string
  detail?: string
  errors?: Record<string, string[]>
  traceId?: string
  code?: string

  constructor(init: ProblemDetails & { status: number }) {
    super(init.detail ?? init.title ?? `HTTP ${init.status}`)
    this.name = 'ApiError'
    this.status = init.status
    this.title = init.title
    this.detail = init.detail
    this.errors = init.errors
    this.traceId = init.traceId
    this.code = init.code
  }
}

/** The server could not be reached at all (offline, DNS, server down): no HTTP answer came back. */
export class NetworkError extends Error {
  constructor() {
    super('เชื่อมต่อเซิร์ฟเวอร์ไม่ได้ ตรวจสอบอินเทอร์เน็ตแล้วลองใหม่')
    this.name = 'NetworkError'
  }
}

/** fetch, with the browser's English "Failed to fetch" replaced by a NetworkError. Cancellations pass through. */
async function request(url: string, init: RequestInit): Promise<Response> {
  try {
    return await fetch(url, init)
  } catch (error) {
    throw error instanceof TypeError ? new NetworkError() : error
  }
}

export interface ApiFetchOptions {
  method?: string
  json?: unknown
  signal?: AbortSignal
  /** Return the body as a file instead of JSON (report downloads). */
  blob?: boolean
  /** A multipart body (file uploads); the browser sets its Content-Type with the boundary. */
  form?: FormData
}

// The access token lives only in memory; the refresh token is an HttpOnly cookie.
let accessToken: string | null = null
let onAuthFailure: () => void = () => {}
let refreshInFlight: Promise<AuthResponse | null> | null = null
// Resolves to true when the logout in progress succeeded.
let logoutInFlight: Promise<boolean> | null = null

export function setAccessToken(token: string | null): void {
  accessToken = token
}

export function setAuthFailureHandler(handler: () => void): void {
  onAuthFailure = handler
}

/**
 * Gets a new access token from the refresh cookie, or null when the session is over.
 * Throws when the server could not answer, because the session may still be valid.
 * Refresh tokens are single use, so tabs take turns: a tab reusing a spent token would end the session.
 */
export function refreshSession(): Promise<AuthResponse | null> {
  refreshInFlight ??= refreshUnlessLoggedOut().finally(() => {
    refreshInFlight = null
  })
  return refreshInFlight
}

/**
 * Ends this browser's session on the server, one step at a time with refreshes in every tab:
 * a refresh finishing later could otherwise bring the session back. Rejects if the server did not confirm.
 */
export async function logoutSession(): Promise<void> {
  const logout = requestLogout()
  logoutInFlight = logout.then(
    () => true,
    () => false,
  )
  try {
    await logout
  } finally {
    logoutInFlight = null
  }
}

export async function apiFetch<T>(path: string, options: ApiFetchOptions = {}): Promise<T> {
  let response = await send(path, options)

  if (response.status === 401 && !path.startsWith('/auth/')) {
    const session = await refreshSession()
    if (session) {
      response = await send(path, options)
    }
    if (!session || response.status === 401) {
      onAuthFailure()
    }
  }

  if (!response.ok) {
    throw await toApiError(response)
  }

  return (options.blob ? await response.blob() : await readBody(response)) as T
}

function withRefreshLock<T>(task: () => Promise<T>): Promise<T> {
  const locks = globalThis.navigator?.locks
  return locks ? (locks.request(REFRESH_LOCK, task) as Promise<T>) : task()
}

async function refreshUnlessLoggedOut(): Promise<AuthResponse | null> {
  if (await logoutInFlight) return null
  return withRefreshLock(requestRefresh)
}

async function requestLogout(): Promise<void> {
  await refreshInFlight?.catch(() => null)
  await withRefreshLock(() => apiFetch<void>('/auth/logout', { method: 'POST' }))
}

async function requestRefresh(): Promise<AuthResponse | null> {
  const response = await request(`${API_PREFIX}/auth/refresh`, { method: 'POST', credentials: 'include' })
  if (response.status === 401) {
    accessToken = null
    return null
  }
  // A server failure says nothing about the session: open forms stay on screen and can be saved again.
  if (!response.ok) {
    throw await toApiError(response)
  }

  const session = (await response.json()) as AuthResponse
  accessToken = session.accessToken
  return session
}

function send(path: string, { method = 'GET', json, form, signal }: ApiFetchOptions): Promise<Response> {
  const headers: Record<string, string> = {}
  if (accessToken) headers.Authorization = `Bearer ${accessToken}`
  if (json !== undefined) headers['Content-Type'] = 'application/json'

  return request(`${API_PREFIX}${path}`, {
    method,
    headers,
    credentials: 'include',
    signal,
    body: form ?? (json === undefined ? undefined : JSON.stringify(json)),
  })
}

async function readBody(response: Response): Promise<unknown> {
  const text = await response.text()
  return text ? JSON.parse(text) : undefined
}

async function toApiError(response: Response): Promise<ApiError> {
  let problem: ProblemDetails = {}
  try {
    problem = (await readBody(response)) as ProblemDetails
  } catch {
    // A proxy error page is not JSON; the status alone still describes it.
  }
  return new ApiError({ ...problem, status: response.status })
}
