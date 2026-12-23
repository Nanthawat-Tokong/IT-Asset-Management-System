import { beforeEach, describe, expect, it, vi } from 'vitest'
import { jsonResponse, mockFetch, problem } from '../test/helpers'
import { ApiError, NetworkError, apiFetch, logoutSession, refreshSession, setAccessToken, setAuthFailureHandler } from './api'

const REFRESH = '/api/v1/auth/refresh'
const LOGOUT = '/api/v1/auth/logout'

const session = { accessToken: 'new', expiresAt: '2030-01-01T00:00:00Z', user: { id: 'u1' } }

function authHeader(init: RequestInit): string | undefined {
  return (init.headers as Record<string, string>).Authorization
}

function deferred<T>() {
  let resolve!: (value: T) => void
  const promise = new Promise<T>((done) => {
    resolve = done
  })
  return { promise, resolve }
}

/** Replaces fetch with one that may hold chosen paths open, and records the order of the calls. */
function recordFetch(answers: Record<string, Promise<Response> | (() => Response)>) {
  const calls: string[] = []
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const path = String(input)
      calls.push(path)
      const answer = answers[path]
      return typeof answer === 'function' ? answer() : answer
    }),
  )
  return calls
}

const nextTurn = () => new Promise((resolve) => setTimeout(resolve))

describe('apiFetch', () => {
  beforeEach(() => {
    setAccessToken('old')
    setAuthFailureHandler(() => {})
  })

  it('adds the API prefix, credentials and bearer token', async () => {
    const fetchMock = mockFetch(() => jsonResponse({ ok: true }))

    await expect(apiFetch('/assets')).resolves.toEqual({ ok: true })

    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/v1/assets')
    expect(init?.credentials).toBe('include')
    expect(authHeader(init!)).toBe('Bearer old')
  })

  it('sends JSON bodies', async () => {
    const fetchMock = mockFetch(() => jsonResponse({}))

    await apiFetch('/assets', { method: 'POST', json: { brand: 'HP' } })

    const init = fetchMock.mock.calls[0][1]!
    expect(init.method).toBe('POST')
    expect(init.body).toBe('{"brand":"HP"}')
    expect((init.headers as Record<string, string>)['Content-Type']).toBe('application/json')
  })

  it('returns undefined for 204', async () => {
    mockFetch(() => jsonResponse(undefined, 204))

    await expect(apiFetch('/departments/1', { method: 'DELETE' })).resolves.toBeUndefined()
  })

  it('retries once after refreshing on 401', async () => {
    let calls = 0
    const fetchMock = mockFetch((path) => {
      if (path === '/api/v1/auth/refresh') return jsonResponse(session)
      calls += 1
      return calls === 1 ? problem(401, 'กรุณาเข้าสู่ระบบ') : jsonResponse({ items: [] })
    })

    await expect(apiFetch('/assets')).resolves.toEqual({ items: [] })

    const retry = fetchMock.mock.calls[2]
    expect(retry[0]).toBe('/api/v1/assets')
    expect(authHeader(retry[1]!)).toBe('Bearer new')
  })

  it('repeats the original body when retrying a save', async () => {
    let saves = 0
    const fetchMock = mockFetch((path) => {
      if (path === '/api/v1/auth/refresh') return jsonResponse(session)
      saves += 1
      return saves === 1 ? problem(401, 'กรุณาเข้าสู่ระบบ') : jsonResponse({ id: 'a1' })
    })

    await apiFetch('/assets', { method: 'POST', json: { brand: 'HP' } })

    expect(fetchMock.mock.calls[2][1]?.body).toBe('{"brand":"HP"}')
  })

  it('shares one refresh call across concurrent 401s', async () => {
    const seen = new Map<string, number>()
    const fetchMock = mockFetch((path) => {
      if (path === '/api/v1/auth/refresh') return jsonResponse(session)
      const count = (seen.get(path) ?? 0) + 1
      seen.set(path, count)
      return count === 1 ? problem(401, 'กรุณาเข้าสู่ระบบ') : jsonResponse({})
    })

    await Promise.all([apiFetch('/a'), apiFetch('/b'), apiFetch('/c')])

    expect(fetchMock.mock.calls.filter(([url]) => url === '/api/v1/auth/refresh')).toHaveLength(1)
  })

  it('calls the auth failure handler when refresh fails', async () => {
    const onFailure = vi.fn()
    setAuthFailureHandler(onFailure)
    mockFetch(() => problem(401, 'กรุณาเข้าสู่ระบบ'))

    await expect(apiFetch('/assets')).rejects.toBeInstanceOf(ApiError)

    expect(onFailure).toHaveBeenCalledOnce()
  })

  it('keeps the session and reports the error when refresh fails on the server', async () => {
    const onFailure = vi.fn()
    setAuthFailureHandler(onFailure)
    mockFetch((path) => (path === '/api/v1/auth/refresh' ? problem(500, 'เกิดข้อผิดพลาดภายในระบบ') : problem(401, 'กรุณาเข้าสู่ระบบ')))

    await expect(apiFetch('/assets/a1', { method: 'PUT', json: {} })).rejects.toMatchObject({
      status: 500,
      message: 'เกิดข้อผิดพลาดภายในระบบ',
    })

    expect(onFailure).not.toHaveBeenCalled()
  })

  it('can save again after the server recovers from a failed refresh', async () => {
    let refreshes = 0
    let saves = 0
    mockFetch((path) => {
      if (path === '/api/v1/auth/refresh') {
        refreshes += 1
        return refreshes === 1 ? problem(503, 'ระบบไม่พร้อมใช้งาน') : jsonResponse(session)
      }
      saves += 1
      return saves < 3 ? problem(401, 'กรุณาเข้าสู่ระบบ') : jsonResponse({ id: 'a1' })
    })

    await expect(apiFetch('/assets/a1', { method: 'PUT', json: {} })).rejects.toMatchObject({ status: 503 })

    await expect(apiFetch('/assets/a1', { method: 'PUT', json: {} })).resolves.toEqual({ id: 'a1' })
  })

  it('does not refresh for /auth/* calls', async () => {
    const fetchMock = mockFetch(() => problem(401, 'ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง'))

    await expect(apiFetch('/auth/login', { method: 'POST', json: {} })).rejects.toMatchObject({ status: 401 })

    expect(fetchMock).toHaveBeenCalledOnce()
  })

  it('throws ApiError with field errors on 400', async () => {
    mockFetch(() => problem(400, 'ข้อมูลไม่ถูกต้อง', { code: ["รหัส 'IT' มีอยู่แล้ว"] }))

    const error = await apiFetch('/departments').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({
      status: 400,
      message: 'ข้อมูลไม่ถูกต้อง',
      errors: { code: ["รหัส 'IT' มีอยู่แล้ว"] },
      traceId: 'trace-1',
    })
  })

  it('still throws ApiError when the error body is not JSON', async () => {
    mockFetch(() => new Response('Bad gateway', { status: 502 }))

    await expect(apiFetch('/assets')).rejects.toMatchObject({ status: 502 })
  })

  it('reports a network failure in Thai, not as a browser message', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.reject(new TypeError('Failed to fetch'))))

    const error = await apiFetch('/assets').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(NetworkError)
    expect(error).not.toBeInstanceOf(ApiError)
    expect((error as Error).message).toBe('เชื่อมต่อเซิร์ฟเวอร์ไม่ได้ ตรวจสอบอินเทอร์เน็ตแล้วลองใหม่')
  })

  it('reports a network failure during refresh in Thai too', async () => {
    setAccessToken(null)
    vi.stubGlobal('fetch', vi.fn(() => Promise.reject(new TypeError('Failed to fetch'))))

    await expect(refreshSession()).rejects.toBeInstanceOf(NetworkError)
  })

  it('leaves a cancelled request as a cancellation', async () => {
    const abort = new DOMException('The operation was aborted.', 'AbortError')
    vi.stubGlobal('fetch', vi.fn(() => Promise.reject(abort)))

    await expect(apiFetch('/assets')).rejects.toBe(abort)
  })
})

describe('logoutSession', () => {
  it('waits for a refresh in progress, so the newest token is the one ended', async () => {
    const refresh = deferred<Response>()
    const calls = recordFetch({ [REFRESH]: refresh.promise, [LOGOUT]: () => jsonResponse(undefined, 204) })

    const refreshing = refreshSession()
    const logout = logoutSession()
    await nextTurn()
    expect(calls).toEqual([REFRESH])

    refresh.resolve(jsonResponse(session))
    await refreshing
    await logout
    expect(calls).toEqual([REFRESH, LOGOUT])
  })

  it('does not start a refresh while logging out', async () => {
    const logoutAnswer = deferred<Response>()
    const calls = recordFetch({ [LOGOUT]: logoutAnswer.promise })

    const logout = logoutSession()
    await nextTurn()
    const refreshing = refreshSession()
    await nextTurn()
    logoutAnswer.resolve(jsonResponse(undefined, 204))

    await logout
    await expect(refreshing).resolves.toBeNull()
    expect(calls).toEqual([LOGOUT])
  })

  it('reports a failed logout and leaves the session able to refresh', async () => {
    const calls = recordFetch({ [LOGOUT]: () => problem(500, 'เกิดข้อผิดพลาดภายในระบบ'), [REFRESH]: () => jsonResponse(session) })

    await expect(logoutSession()).rejects.toMatchObject({ status: 500 })

    await expect(refreshSession()).resolves.toMatchObject({ accessToken: 'new' })
    expect(calls).toEqual([LOGOUT, REFRESH])
  })

  it('holds the lock shared with refreshes in other tabs', async () => {
    const request = vi.fn((_name: string, task: () => Promise<unknown>) => task())
    Object.defineProperty(navigator, 'locks', { configurable: true, value: { request } })
    recordFetch({ [LOGOUT]: () => jsonResponse(undefined, 204) })

    try {
      await logoutSession()
      expect(request).toHaveBeenCalledWith('itasset-refresh', expect.any(Function))
    } finally {
      Reflect.deleteProperty(navigator, 'locks')
    }
  })
})

describe('refreshSession', () => {
  it('stores the new token', async () => {
    setAccessToken(null)
    const fetchMock = mockFetch((path) => (path === '/api/v1/auth/refresh' ? jsonResponse(session) : jsonResponse({})))

    await expect(refreshSession()).resolves.toMatchObject({ accessToken: 'new' })
    await apiFetch('/assets')

    expect(authHeader(fetchMock.mock.calls[1][1]!)).toBe('Bearer new')
  })

  it('returns null and forgets the token when refused', async () => {
    setAccessToken('old')
    const fetchMock = mockFetch((path) => (path === '/api/v1/auth/refresh' ? problem(401, 'x') : jsonResponse({})))

    await expect(refreshSession()).resolves.toBeNull()
    await apiFetch('/auth/me')

    expect(authHeader(fetchMock.mock.calls[1][1]!)).toBeUndefined()
  })
})
