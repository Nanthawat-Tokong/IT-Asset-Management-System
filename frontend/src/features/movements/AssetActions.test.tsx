import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes, type FetchHandler } from '../../test/helpers'
import type { AssetDetailDto, AssetStatus, MovementDto } from '../../types/api'
import { AssetDetailPage } from '../assets/AssetDetailPage'

vi.mock('qrcode.react', () => ({
  QRCodeSVG: ({ value }: { value: string }) => <svg data-testid="qr" data-value={value} />,
}))

const base = {
  id: 'a1', assetCode: 'IT-000001', govAssetNo: null, categoryId: 'c1', categoryName: 'คอมพิวเตอร์', categoryKind: 'HARDWARE',
  brand: 'HP', model: 'ProDesk', spec: null, serialNumber: null, purchaseDate: null, purchasePrice: null, vendorId: null,
  vendorName: null, vendorServiceDeskPhone: null, contractId: null, contractNo: null, warrantyStart: null, warrantyEnd: null,
  hasLicenseKey: false, licenseExpiry: null, locationId: 'l1', locationName: 'ห้องไอที', departmentId: null, departmentName: null,
  holderUserId: null, holderName: null, status: 'SPARE', nextMaintenanceDate: null, qrRaw: null, notes: null, rowVersion: 1,
  createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z',
} as AssetDetailDto

const movement: MovementDto = {
  id: 'm1', type: 'ASSIGN', fromHolderName: null, toHolderName: 'สมชาย ใจดี', fromLocationName: 'ห้องไอที', toLocationName: 'ห้องไอที',
  fromDepartmentName: null, toDepartmentName: null, loanRequestId: null, performedByName: 'เจ้าหน้าที่ หนึ่ง',
  performedAt: '2026-01-01T03:00:00Z', note: 'ใช้งานประจำ',
}

function render(status: AssetStatus, extra?: FetchHandler) {
  const fetchMock = mockFetch((path, init) => {
    const special = extra?.(path, init)
    if (special) return special
    if (path.startsWith('/api/v1/assets/a1/movements')) return jsonResponse({ items: [movement], page: 1, pageSize: 100, total: 1 })
    if (path.startsWith('/api/v1/locations') || path.startsWith('/api/v1/departments')) {
      return jsonResponse({ items: [{ id: 'l2', code: 'L2', name: 'ห้องประชุม', isActive: true }], page: 1, pageSize: 500, total: 1 })
    }
    return jsonResponse({ ...base, status })
  })
  renderRoutes([{ path: '/assets/:id', element: <AssetDetailPage /> }], '/assets/a1', fakeAuth('STAFF'))
  return fetchMock
}

describe('asset movement actions', () => {
  it('shows the movement history in its own tab', async () => {
    render('SPARE')

    await userEvent.setup().click(await screen.findByRole('tab', { name: 'ความเคลื่อนไหว' }))

    expect(await screen.findByText('ผู้ถือ: - → สมชาย ใจดี')).toBeInTheDocument()
    expect(screen.getByText('ใช้งานประจำ')).toBeInTheDocument()
    expect(screen.getByText('โดย เจ้าหน้าที่ หนึ่ง')).toBeInTheDocument()
  })

  it.each([
    ['SPARE', ['มอบหมาย', 'โอนย้าย'], ['คืนเข้าคลัง']],
    ['IN_USE', ['คืนเข้าคลัง', 'โอนย้าย'], ['มอบหมาย']],
    ['REPAIR', [], ['มอบหมาย', 'คืนเข้าคลัง', 'โอนย้าย']],
    ['DISPOSED', [], ['มอบหมาย', 'คืนเข้าคลัง', 'โอนย้าย']],
  ] as [AssetStatus, string[], string[]][])('offers the right buttons for %s', async (status, shown, hidden) => {
    render(status)
    await screen.findByText('HP ProDesk')

    for (const name of shown) expect(screen.getByRole('button', { name })).toBeInTheDocument()
    for (const name of hidden) expect(screen.queryByRole('button', { name })).not.toBeInTheDocument()
  })

  it('returns an asset to stock after confirmation', async () => {
    const fetchMock = render('IN_USE', (path, init) =>
      path === '/api/v1/assets/a1/unassign' && init.method === 'POST' ? jsonResponse({ ...base, status: 'SPARE' }) : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'คืนเข้าคลัง' }))
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'คืนเข้าคลัง' }))

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([url, init]) => String(url).endsWith('/assets/a1/unassign') && init?.method === 'POST')).toBe(true),
    )
  })

  it('transfers to another place and shows the server message when refused', async () => {
    const fetchMock = render('SPARE', (path, init) =>
      path === '/api/v1/assets/a1/transfer' && init.method === 'POST' ? problem(409, 'สถานะของทรัพย์สินไม่อนุญาตให้ทำรายการนี้') : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'โอนย้าย' }))
    await user.selectOptions(await screen.findByLabelText('สถานที่ใหม่'), 'l2')
    await user.click(screen.getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url).endsWith('/assets/a1/transfer'))!
      expect(JSON.parse(String(call[1]?.body))).toMatchObject({ toLocationId: 'l2' })
    })
    expect(await screen.findByText('สถานะของทรัพย์สินไม่อนุญาตให้ทำรายการนี้')).toBeInTheDocument()
  })
})
