import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, renderRoutes, type FetchHandler } from '../../test/helpers'
import type { MaintenanceDto } from '../../types/api'
import { MaintenanceQueuePage } from './MaintenanceQueuePage'

const job: MaintenanceDto = {
  id: 'j1', assetId: 'a1', assetCode: 'IT-000001', assetName: 'HP ProDesk', kind: 'REPAIR', symptom: 'เปิดไม่ติด', status: 'OPEN',
  reportedByName: 'สมชาย', assignedToName: null, vendorTicketNo: null, cost: null, resolution: null,
  reportedAt: '2026-11-18T00:00:00Z', resolvedAt: null, warrantyEnd: '2099-01-01', serviceDeskPhone: '02-202-1133', contractNo: 'จพ.038/2568',
}

function render(item: MaintenanceDto, extra?: FetchHandler) {
  const fetchMock = mockFetch((path, init) => extra?.(path, init) ?? jsonResponse({ items: [item], page: 1, pageSize: 20, total: 1 }))
  renderRoutes([{ path: '/maintenance', element: <MaintenanceQueuePage /> }], '/maintenance', fakeAuth('STAFF'))
  return fetchMock
}

describe('MaintenanceQueuePage', () => {
  it('links the asset code to the asset page', async () => {
    render(job)

    expect(await screen.findByRole('link', { name: 'IT-000001' })).toHaveAttribute('href', '/assets/a1')
  })

  it('offers only the actions that fit each status', async () => {
    render(job)

    expect(await screen.findByRole('button', { name: 'รับงาน' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'เสร็จสิ้น' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'ส่งผู้ขาย' })).not.toBeInTheDocument()
  })

  it('starts an open job', async () => {
    const fetchMock = render(job, (path, init) =>
      path === '/api/v1/maintenance/j1/start' && init.method === 'POST' ? jsonResponse({ ...job, status: 'IN_PROGRESS' }) : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'รับงาน' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'รับงาน' }))

    await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => String(url).endsWith('/j1/start'))).toBe(true))
  })

  it('shows the service desk and contract when sending a job in warranty to the vendor', async () => {
    const fetchMock = render({ ...job, status: 'IN_PROGRESS' }, (path, init) =>
      path === '/api/v1/maintenance/j1/send-to-vendor' && init.method === 'POST' ? jsonResponse({ ...job, status: 'SENT_TO_VENDOR' }) : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'ส่งผู้ขาย' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByText('02-202-1133')).toBeInTheDocument()
    expect(within(dialog).getByText('จพ.038/2568')).toBeInTheDocument()
    await user.type(within(dialog).getByLabelText(/เลขใบงาน/), 'TK-9')
    await user.click(within(dialog).getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url).endsWith('/send-to-vendor'))!
      expect(JSON.parse(String(call[1]?.body))).toEqual({ vendorTicketNo: 'TK-9' })
    })
  })

  it('hides "send to vendor" outside the warranty', async () => {
    render({ ...job, status: 'IN_PROGRESS', warrantyEnd: '2020-01-01' })

    expect(await screen.findByRole('button', { name: 'เสร็จสิ้น' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'ส่งผู้ขาย' })).not.toBeInTheDocument()
  })

  it('resolves with a result and a cost', async () => {
    const fetchMock = render({ ...job, status: 'SENT_TO_VENDOR' }, (path, init) =>
      path === '/api/v1/maintenance/j1/resolve' && init.method === 'POST' ? jsonResponse({ ...job, status: 'RESOLVED' }) : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'เสร็จสิ้น' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText(/ผลการซ่อม/), 'เปลี่ยนแรม')
    await user.type(within(dialog).getByLabelText(/ค่าใช้จ่าย/), '1500')
    await user.click(within(dialog).getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url).endsWith('/resolve'))!
      expect(JSON.parse(String(call[1]?.body))).toEqual({ resolution: 'เปลี่ยนแรม', cost: 1500 })
    })
  })
})
