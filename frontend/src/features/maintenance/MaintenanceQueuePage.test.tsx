import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, renderRoutes, type FetchHandler } from '../../test/helpers'
import type { MaintenanceDto } from '../../types/api'
import { MaintenanceQueuePage } from './MaintenanceQueuePage'

const job: MaintenanceDto = {
  id: 'j1', assetId: 'a1', assetCode: 'IT-000001', assetName: 'HP ProDesk', kind: 'REPAIR', symptom: 'เปิดไม่ติด', status: 'OPEN',
  reportedByName: 'สมชาย', assignedToId: null, assignedToName: null, vendorTicketNo: null, cost: null, resolution: null,
  reportedAt: '2026-11-18T00:00:00Z', resolvedAt: null, warrantyEnd: '2099-01-01', serviceDeskPhone: '02-202-1133', contractNo: 'จพ.038/2568',
}

function render(item: MaintenanceDto, extra?: FetchHandler, path = '/maintenance') {
  const fetchMock = mockFetch((url, init) => extra?.(url, init) ?? jsonResponse({ items: [item], page: 1, pageSize: 20, total: 1 }))
  renderRoutes([{ path: '/maintenance', element: <MaintenanceQueuePage /> }], path, fakeAuth('STAFF'))
  return fetchMock
}

const assignees = [
  { id: 's1', fullName: 'สมชาย ช่างไอที' },
  { id: 's2', fullName: 'สมหญิง ช่างไอที' },
]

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

  describe('assigning a repair', () => {
    it('shows who repairs each job', async () => {
      render({ ...job, assignedToId: 's1', assignedToName: 'สมชาย ช่างไอที' })

      expect(await screen.findByRole('columnheader', { name: 'ผู้ซ่อม' })).toBeInTheDocument()
      expect(screen.getByText('สมชาย ช่างไอที')).toBeInTheDocument()
    })

    it('gives a job to a staff member chosen from the list', async () => {
      const fetchMock = render({ ...job, assignedToId: 's1', assignedToName: 'สมชาย ช่างไอที' }, (path, init) => {
        if (path === '/api/v1/maintenance/assignees') return jsonResponse(assignees)
        if (path === '/api/v1/maintenance/j1/assign' && init.method === 'POST') return jsonResponse({ ...job, assignedToId: 's2' })
        return undefined
      })
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: 'มอบหมาย' }))
      const dialog = await screen.findByRole('dialog', { name: 'มอบหมายงานซ่อม' })
      const select = within(dialog).getByLabelText(/ผู้ซ่อม/)
      await waitFor(() => expect(select).toHaveValue('s1'))
      await user.selectOptions(select, 's2')
      await user.click(within(dialog).getByRole('button', { name: 'บันทึก' }))

      await waitFor(() => {
        const call = fetchMock.mock.calls.find(([url]) => String(url).endsWith('/j1/assign'))
        expect(JSON.parse(String(call?.[1]?.body))).toEqual({ assigneeId: 's2' })
      })
      expect(await screen.findByText('มอบหมายงานแล้ว')).toBeInTheDocument()
    })

    it('offers no assigning for a closed job', async () => {
      render({ ...job, status: 'RESOLVED' })

      await screen.findByRole('link', { name: 'IT-000001' })
      expect(screen.queryByRole('button', { name: 'มอบหมาย' })).not.toBeInTheDocument()
    })

    it('"งานของฉัน" asks only for my jobs, and a link from a notification opens with it ticked', async () => {
      const fetchMock = render(job, undefined, '/maintenance?mine=true')

      expect(await screen.findByRole('checkbox', { name: 'งานของฉัน' })).toBeChecked()
      await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => String(url).includes('mine=true'))).toBe(true))

      await userEvent.click(screen.getByRole('checkbox', { name: 'งานของฉัน' }))
      await waitFor(() => expect(String(fetchMock.mock.calls.at(-1)?.[0])).not.toContain('mine'))
    })
  })
})
