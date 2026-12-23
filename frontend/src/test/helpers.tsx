import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render } from '@testing-library/react'
import type { ReactElement } from 'react'
import { createMemoryRouter, RouterProvider, type RouteObject } from 'react-router'
import { Toaster } from 'sonner'
import { vi } from 'vitest'
import { AuthContext, type AuthContextValue } from '../auth/useAuth'
import type { Role } from '../types/api'

export function jsonResponse(body?: unknown, status = 200): Response {
  const isEmpty = body === undefined
  return new Response(isEmpty ? null : JSON.stringify(body), {
    status,
    headers: isEmpty ? {} : { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json' },
  })
}

export function problem(status: number, detail: string, errors?: Record<string, string[]>): Response {
  return jsonResponse({ status, title: 'ผิดพลาด', detail, errors, traceId: 'trace-1' }, status)
}

export type FetchHandler = (path: string, init: RequestInit) => Response | Promise<Response> | undefined

/** Replaces fetch. The handler gets the path with query string; returning nothing fails the test. */
export function mockFetch(handler: FetchHandler) {
  const fetchMock = vi.fn(async (input: RequestInfo | URL, init: RequestInit = {}) => {
    const path = String(input)
    const response = handler(path, init)
    if (!response) throw new Error(`Unexpected request: ${init.method ?? 'GET'} ${path}`)
    return response
  })
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

export function fakeAuth(role: Role = 'STAFF', overrides: Partial<AuthContextValue> = {}): AuthContextValue {
  return {
    status: 'authenticated',
    user: { id: 'u1', username: 'tester', fullName: 'ผู้ทดสอบ', role, mustChangePassword: false, isDirectoryAccount: false },
    login: vi.fn(),
    logout: vi.fn(),
    changePassword: vi.fn(),
    ...overrides,
  }
}

export function newQueryClient(): QueryClient {
  return new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } })
}

/** Renders routes in memory with the app's providers. Returns the router so tests can read the location. */
export function renderRoutes(routes: RouteObject[], initialPath: string, auth: AuthContextValue = fakeAuth()) {
  const router = createMemoryRouter(routes, { initialEntries: [initialPath] })
  const queryClient = newQueryClient()
  const view = render(
    <QueryClientProvider client={queryClient}>
      <AuthContext.Provider value={auth}>
        <RouterProvider router={router} />
        <Toaster />
      </AuthContext.Provider>
    </QueryClientProvider>,
  )
  return { router, queryClient, ...view }
}

export function renderPage(element: ReactElement, path = '/', auth?: AuthContextValue) {
  return renderRoutes([{ path: '*', element }], path, auth)
}
