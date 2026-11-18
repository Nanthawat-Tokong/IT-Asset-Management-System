import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes } from '../../test/helpers'
import type { AssetDetailDto, Role } from '../../types/api'
import { AssetDetailPage } from './AssetDetailPage'

vi.mock('qrcode.react', () => ({
  QRCodeSVG: ({ value }: { value: string }) => <svg data-testid="qr" data-value={value} />,
}))

const asset: AssetDetailDto = {
  id: 'a1',
  assetCode: 'IT-000001',
  govAssetNo: '7440-001-0001/68',
  categoryId: 'c1',
  categoryName: 'คอมพิวเตอร์',
  categoryKind: 'HARDWARE',
  brand: 'HP',
  model: 'ProDesk 400 G9',
  spec: null,
  serialNumber: '4CE509C1PX',
  purchaseDate: '2025-04-01',
  purchasePrice: 28500,
  vendorId: 'v1',
  vendorName: 'บริษัท มิชชั่น',
  vendorServiceDeskPhone: '02-202-1133',
  contractId: 'c9',
  contractNo: 'จพ.(สบส.) 038/2568',
  warrantyStart: '2025-04-01',
  warrantyEnd: '2028-03-31',
  licenseKey: null,
  licenseExpiry: null,
  locationId: 'l1',
  locationName: 'ห้องไอที',
  departmentId: null,
  departmentName: null,
  holderUserId: null,
  holderName: 'สมชาย ใจดี',
  status: 'IN_USE',
  nextMaintenanceDate: null,
  qrRaw: null,
  notes: null,
  rowVersion: 1,
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
}

const routes = [{ path: '/assets/:id', element: <AssetDetailPage /> }]

function renderDetail(role: Role, item: AssetDetailDto = asset) {
  const fetchMock = mockFetch((path) =>
    path.startsWith('/api/v1/audit-logs')
      ? jsonResponse({
          items: [
            {
              id: 1,
              at: '2026-01-01T03:00:00Z',
              userId: 'u1',
              userFullName: 'ผู้ดูแล ระบบ',
              action: 'UPDATE',
              entityType: 'Asset',
              entityId: 'a1',
              before: { notes: 'เดิม' },
              after: { notes: 'ใหม่' },
              ip: null,
            },
          ],
          page: 1,
          pageSize: 50,
          total: 1,
        })
      : jsonResponse(item),
  )
  renderRoutes(routes, '/assets/a1', fakeAuth(role))
  return fetchMock
}

describe('AssetDetailPage', () => {
  it('shows the asset with Thai dates and the service desk number', async () => {
    renderDetail('STAFF')

    expect(await screen.findByText('4CE509C1PX')).toBeInTheDocument()
    expect(screen.getAllByText('1 เม.ย. 2568').length).toBeGreaterThan(0)
    expect(screen.getByText('31 มี.ค. 2571')).toBeInTheDocument()
    expect(screen.getByText('02-202-1133')).toBeInTheDocument()
    expect(screen.getByText('สมชาย ใจดี')).toBeInTheDocument()
  })

  it('shows history tab for ADMIN only', async () => {
    renderDetail('STAFF')
    await screen.findByText('4CE509C1PX')

    expect(screen.queryByRole('tab', { name: 'ประวัติการแก้ไข' })).not.toBeInTheDocument()
  })

  it('loads the change history when an admin opens the tab', async () => {
    const fetchMock = renderDetail('ADMIN')

    await userEvent.setup().click(await screen.findByRole('tab', { name: 'ประวัติการแก้ไข' }))

    expect(await screen.findByText('ผู้ดูแล ระบบ')).toBeInTheDocument()
    const url = fetchMock.mock.calls.map(([called]) => String(called)).find((called) => called.includes('audit-logs'))!
    expect(url).toContain('entityType=Asset')
    expect(url).toContain('entityId=a1')
  })

  it('does not request the audit log for staff', async () => {
    const fetchMock = renderDetail('STAFF')
    await screen.findByText('4CE509C1PX')

    expect(fetchMock.mock.calls.some(([url]) => String(url).includes('audit-logs'))).toBe(false)
  })

  it('has an edit button for assets in service', async () => {
    renderDetail('STAFF')

    expect(await screen.findByRole('link', { name: 'แก้ไข' })).toHaveAttribute('href', '/assets/a1/edit')
  })

  it('hides edit button for DISPOSED assets', async () => {
    renderDetail('STAFF', { ...asset, status: 'DISPOSED' })
    await screen.findByText('4CE509C1PX')

    expect(screen.queryByRole('link', { name: 'แก้ไข' })).not.toBeInTheDocument()
  })

  it('shows license details only for software', async () => {
    renderDetail('STAFF', { ...asset, categoryKind: 'SOFTWARE', licenseKey: 'KEY-1', licenseExpiry: '2027-01-01' })

    expect(await screen.findByText('KEY-1')).toBeInTheDocument()
  })

  it('encodes origin + /a/ + code in the QR', async () => {
    renderDetail('STAFF')

    const qr = await screen.findByTestId('qr')

    expect(qr).toHaveAttribute('data-value', `${window.location.origin}/a/IT-000001`)
  })

  it('reports an asset that does not exist', async () => {
    mockFetch(() => problem(404, 'ไม่พบข้อมูล'))
    renderRoutes(routes, '/assets/a1', fakeAuth('STAFF'))

    expect(await screen.findByText('ไม่พบทรัพย์สิน')).toBeInTheDocument()
  })
})
