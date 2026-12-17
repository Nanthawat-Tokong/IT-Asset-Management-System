import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes } from '../../test/helpers'
import type { AssetDetailDto, DepreciationDto } from '../../types/api'
import { AssetDetailPage } from '../assets/AssetDetailPage'

vi.mock('qrcode.react', () => ({
  QRCodeSVG: ({ value }: { value: string }) => <svg data-testid="qr" data-value={value} />,
}))

const asset = {
  id: 'a1', assetCode: 'IT-000001', govAssetNo: null, categoryId: 'c1', categoryName: 'คอมพิวเตอร์', categoryKind: 'HARDWARE',
  brand: 'HP', model: 'ProDesk', spec: null, serialNumber: null, purchaseDate: '2025-10-01', purchasePrice: 30001, vendorId: null,
  vendorName: null, vendorServiceDeskPhone: null, contractId: null, contractNo: null, warrantyStart: null, warrantyEnd: null,
  hasLicenseKey: false, licenseExpiry: null, locationId: 'l1', locationName: 'ห้องไอที', departmentId: null, departmentName: null,
  holderUserId: null, holderName: null, status: 'SPARE', nextMaintenanceDate: null, qrRaw: null, notes: null, rowVersion: 1,
  createdAt: '2026-01-01T00:00:00Z', updatedAt: '2026-01-01T00:00:00Z',
} as AssetDetailDto

const depreciation: DepreciationDto = {
  assetId: 'a1', purchasePrice: 30001, asOf: '2026-12-31', accumulatedDepreciation: 12520.55, bookValue: 17480.45,
  schedule: [
    { fiscalYear: 2026, fiscalYearBe: 2569, periodStart: '2025-10-01', periodEnd: '2026-09-30', amount: 10000, accumulatedEnd: 10000, bookValueEnd: 20001 },
  ],
}

function render(status: AssetDetailDto['status'] = 'SPARE', extra?: Parameters<typeof mockFetch>[0]) {
  const fetchMock = mockFetch((path, init) => {
    const special = extra?.(path, init)
    if (special) return special
    if (path.startsWith('/api/v1/assets/a1/depreciation')) return jsonResponse(depreciation)
    if (path.startsWith('/api/v1/assets/a1/movements')) return jsonResponse({ items: [], page: 1, pageSize: 100, total: 0 })
    return jsonResponse({ ...asset, status })
  })
  renderRoutes([{ path: '/assets/:id', element: <AssetDetailPage /> }], '/assets/a1', fakeAuth('STAFF'))
  return fetchMock
}

describe('depreciation and disposal', () => {
  it('shows the book value and the fiscal year schedule in Buddhist years', async () => {
    render()

    await userEvent.setup().click(await screen.findByRole('tab', { name: 'ค่าเสื่อมราคา' }))

    expect(await screen.findByText('17,480.45')).toBeInTheDocument()
    expect(screen.getByText('2569')).toBeInTheDocument()
  })

  it('disposes with the entered details and shows the server message when refused', async () => {
    const fetchMock = render('SPARE', (path, init) =>
      path === '/api/v1/assets/a1/dispose' && init.method === 'POST' ? problem(409, 'ทรัพย์สินถูกจำหน่ายแล้ว ไม่สามารถแก้ไขได้') : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'จำหน่าย' }))
    const dialog = screen.getByRole('dialog')
    expect(within(dialog).getByRole('button', { name: 'จำหน่าย' })).toBeDisabled()
    await user.type(within(dialog).getByLabelText('เหตุผล'), 'ชำรุดเกินซ่อม')
    await user.type(within(dialog).getByLabelText('เลขหนังสืออนุมัติ'), 'พส 12/2569')
    await user.click(within(dialog).getByRole('button', { name: 'จำหน่าย' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url).endsWith('/assets/a1/dispose'))!
      expect(JSON.parse(String(call[1]?.body))).toMatchObject({ method: 'DESTROY', reason: 'ชำรุดเกินซ่อม', approvalDocNo: 'พส 12/2569' })
    })
    expect(await screen.findByText('ทรัพย์สินถูกจำหน่ายแล้ว ไม่สามารถแก้ไขได้')).toBeInTheDocument()
  })

  it('offers no disposal for an asset that is already disposed', async () => {
    render('DISPOSED')
    await screen.findByText('HP ProDesk')
    expect(screen.queryByRole('button', { name: 'จำหน่าย' })).not.toBeInTheDocument()
  })
})
