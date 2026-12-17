import { screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { routes } from './routes'
import { fakeAuth, jsonResponse, mockFetch, renderRoutes } from './test/helpers'

const FORBIDDEN = 'คุณไม่มีสิทธิ์เข้าถึงหน้านี้'

describe.each([
  ['/master/vendors', 'เพิ่มผู้ขาย'],
  ['/master/contracts', 'เพิ่มสัญญา'],
])('%s', (path, addButton) => {
  it('is refused to a general user without calling the API', async () => {
    const fetchMock = mockFetch(() => jsonResponse({ items: [], page: 1, pageSize: 20, total: 0 }))

    renderRoutes(routes, path, fakeAuth('USER'))

    expect(await screen.findByText(FORBIDDEN)).toBeInTheDocument()
    // Only the header's unread-notification badge may call the API; the refused page itself must not.
    const pageCalls = fetchMock.mock.calls.filter(([url]) => !String(url).startsWith('/api/v1/notifications'))
    expect(pageCalls).toHaveLength(0)
  })

  it.each(['ADMIN', 'STAFF'] as const)('opens for %s', async (role) => {
    mockFetch(() => jsonResponse({ items: [], page: 1, pageSize: 20, total: 0 }))

    renderRoutes(routes, path, fakeAuth(role))

    expect(await screen.findByRole('button', { name: addButton })).toBeInTheDocument()
    expect(screen.queryByText(FORBIDDEN)).not.toBeInTheDocument()
  })
})
