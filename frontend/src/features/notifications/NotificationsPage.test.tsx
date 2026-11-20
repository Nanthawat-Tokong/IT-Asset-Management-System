import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, renderRoutes } from '../../test/helpers'
import { NotificationsPage } from './NotificationsPage'

const items = [
  { id: 'n1', type: 'WARRANTY_EXPIRING', assetId: 'a1', message: 'ประกันของ IT-000001 จะหมดอายุใน 20 วัน', link: '/assets/a1', isRead: false, createdAt: '2026-11-18T00:00:00Z' },
  { id: 'n2', type: 'LOAN_REQUESTED', assetId: null, message: 'สมชาย ขอยืมทรัพย์สิน', link: '/loans', isRead: true, createdAt: '2026-11-17T00:00:00Z' },
]

describe('NotificationsPage', () => {
  it('lists notifications and marks one as read', async () => {
    const fetchMock = mockFetch((path, init) => {
      if (path === '/api/v1/notifications/n1/read' && init.method === 'POST') return new Response(null, { status: 204 })
      if (path.startsWith('/api/v1/notifications')) return jsonResponse({ items, page: 1, pageSize: 50, total: 2 })
      if (path === '/api/v1/me/line') return jsonResponse({ enabled: false, linked: false, accountId: null })
      return undefined
    })
    renderRoutes([{ path: '/notifications', element: <NotificationsPage /> }], '/notifications', fakeAuth('USER'))
    const user = userEvent.setup()

    expect(await screen.findByText('ประกันของ IT-000001 จะหมดอายุใน 20 วัน')).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: 'ทำเครื่องหมายว่าอ่านแล้ว' })).toHaveLength(1)
    await user.click(screen.getByRole('button', { name: 'ทำเครื่องหมายว่าอ่านแล้ว' }))

    await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => String(url).endsWith('/notifications/n1/read'))).toBe(true))
  })

  it('says so when there is nothing', async () => {
    mockFetch(() => jsonResponse({ items: [], page: 1, pageSize: 50, total: 0 }))
    renderRoutes([{ path: '/notifications', element: <NotificationsPage /> }], '/notifications', fakeAuth('STAFF'))

    expect(await screen.findByText('ไม่มีการแจ้งเตือน')).toBeInTheDocument()
  })
})
