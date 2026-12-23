import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes, type FetchHandler } from '../../test/helpers'
import type { AssetDetailDto, AssetStatus, MaintenanceDto } from '../../types/api'
import { AssetDetailPage } from '../assets/AssetDetailPage'

vi.mock('qrcode.react', () => ({ QRCodeSVG: () => <svg /> }))

const asset = {
  id: 'a1', assetCode: 'IT-000001', govAssetNo: null, categoryId: 'c1', categoryName: 'คอมพิวเตอร์', categoryKind: 'HARDWARE',
  brand: 'HP', model: 'ProDesk', spec: null, serialNumber: null, purchaseDate: null, purchasePrice: null, vendorId: null,
  vendorName: null, vendorServiceDeskPhone: null, contractId: null, contractNo: null, warrantyStart: null, warrantyEnd: null,
  hasLicenseKey: false, licenseExpiry: null, locationId: 'l1', locationName: 'ห้องไอที', departmentId: null, departmentName: null,
  holderUserId: null, holderName: null, status: 'SPARE', nextMaintenanceDate: null, qrRaw: null, notes: null, rowVersion: 1,
  createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z',
} as AssetDetailDto

const job: MaintenanceDto = {
  id: 'j1', assetId: 'a1', assetCode: 'IT-000001', assetName: 'HP ProDesk', kind: 'REPAIR', symptom: 'เปิดไม่ติด', status: 'RESOLVED',
  reportedByName: 'สมชาย', assignedToId: null, assignedToName: null, vendorTicketNo: null, cost: 1500, resolution: 'เปลี่ยนแรม',
  reportedAt: '2026-11-18T00:00:00Z', resolvedAt: null, warrantyEnd: null, serviceDeskPhone: null, contractNo: null,
}

async function openTab(status: AssetStatus = 'SPARE', extra?: FetchHandler) {
  const fetchMock = mockFetch((path, init) => {
    const special = extra?.(path, init)
    if (special) return special
    if (path.startsWith('/api/v1/assets/a1/maintenance')) return jsonResponse({ items: [job], page: 1, pageSize: 100, total: 1 })
    return jsonResponse({ ...asset, status })
  })
  renderRoutes([{ path: '/assets/:id', element: <AssetDetailPage /> }], '/assets/a1', fakeAuth('STAFF'))
  const user = userEvent.setup()
  await user.click(await screen.findByRole('tab', { name: 'ซ่อม/บำรุงรักษา' }))
  return { fetchMock, user }
}

describe('maintenance tab', () => {
  it('lists the jobs of the asset', async () => {
    await openTab()

    expect(await screen.findByText('เปิดไม่ติด')).toBeInTheDocument()
    expect(screen.getByText('ผล: เปลี่ยนแรม')).toBeInTheDocument()
  })

  it('reports a repair and shows the server message when refused', async () => {
    const { fetchMock, user } = await openTab('SPARE', (path, init) =>
      path === '/api/v1/maintenance' && init.method === 'POST' ? problem(409, 'ข้อมูลซ้ำกับที่มีอยู่แล้ว') : undefined,
    )

    await user.click(await screen.findByRole('button', { name: 'แจ้งซ่อม' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByRole('button', { name: 'บันทึก' })).toBeDisabled()
    await user.type(within(dialog).getByLabelText(/อาการ/), 'จอดับ')
    await user.click(within(dialog).getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url) === '/api/v1/maintenance')!
      expect(JSON.parse(String(call[1]?.body))).toEqual({ assetId: 'a1', symptom: 'จอดับ' })
    })
    expect(await screen.findByText('ข้อมูลซ้ำกับที่มีอยู่แล้ว')).toBeInTheDocument()
  })

  it('records preventive maintenance with the chosen date', async () => {
    const { fetchMock, user } = await openTab('SPARE', (path, init) =>
      path === '/api/v1/maintenance/preventive' && init.method === 'POST' ? jsonResponse(job) : undefined,
    )

    await user.click(await screen.findByRole('button', { name: 'บันทึกบำรุงรักษา' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url).endsWith('/maintenance/preventive'))!
      expect(JSON.parse(String(call[1]?.body))).toMatchObject({ assetId: 'a1', performedOn: expect.stringMatching(/^\d{4}-\d{2}-\d{2}$/) })
    })
  })

  it('offers no actions for a disposed asset', async () => {
    await openTab('DISPOSED')

    expect(await screen.findByText('เปิดไม่ติด')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'แจ้งซ่อม' })).not.toBeInTheDocument()
  })
})
