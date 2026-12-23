import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes, type FetchHandler } from '../../test/helpers'
import type { AssetDetailDto, Role } from '../../types/api'
import { AssetDetailPage } from './AssetDetailPage'

vi.mock('qrcode.react', () => ({
  QRCodeSVG: ({ value, marginSize, bgColor }: { value: string; marginSize?: number; bgColor?: string }) => (
    <svg data-testid="qr" data-value={value} data-margin={marginSize} data-bg={bgColor} />
  ),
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
  hasLicenseKey: false,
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

function renderDetail(role: Role, item: AssetDetailDto = asset, extra?: FetchHandler) {
  const fetchMock = mockFetch((path, init) => {
    const special = extra?.(path, init)
    if (special) return special
    return path.startsWith('/api/v1/audit-logs')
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
      : jsonResponse(item)
  })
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

  describe('license key', () => {
    const MASK = '••••••••'
    const REVEAL_PATH = '/api/v1/assets/a1/license-key/reveal'
    const KEY_PATH = '/api/v1/assets/a1/license-key'
    const software: AssetDetailDto = { ...asset, categoryKind: 'SOFTWARE', hasLicenseKey: true, licenseExpiry: '2027-01-01' }

    function licenseApi(path: string, init: RequestInit) {
      if (path === REVEAL_PATH && init.method === 'POST') return jsonResponse({ licenseKey: 'KEY-1' })
      if (path === KEY_PATH && init.method === 'PUT') return jsonResponse({ ...software, rowVersion: 2 })
      return undefined
    }

    const calls = (fetchMock: ReturnType<typeof renderDetail>, path: string) =>
      fetchMock.mock.calls.filter(([url, init]) => url === path && init?.method !== undefined)

    it('stays hidden until someone asks for it', async () => {
      const fetchMock = renderDetail('STAFF', software, licenseApi)

      expect(await screen.findByText(MASK)).toBeInTheDocument()
      expect(screen.queryByText('KEY-1')).not.toBeInTheDocument()
      expect(calls(fetchMock, REVEAL_PATH)).toHaveLength(0)
    })

    it.each(['ADMIN', 'STAFF'] as const)('can be revealed and hidden again by %s', async (role) => {
      const fetchMock = renderDetail(role, software, licenseApi)
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: 'ดูค่าเต็ม' }))

      expect(await screen.findByText('KEY-1')).toBeInTheDocument()
      expect(calls(fetchMock, REVEAL_PATH)).toHaveLength(1)

      await user.click(screen.getByRole('button', { name: 'ซ่อน' }))

      expect(screen.queryByText('KEY-1')).not.toBeInTheDocument()
      expect(screen.getByText(MASK)).toBeInTheDocument()
    })

    it('asks the server once when the button is pressed twice quickly', async () => {
      let answer!: (response: Response) => void
      const pending = new Promise<Response>((resolve) => {
        answer = resolve
      })
      const reveal = vi.fn(() => pending)
      vi.stubGlobal(
        'fetch',
        vi.fn(async (input: RequestInfo | URL) => (String(input) === REVEAL_PATH ? reveal() : jsonResponse(software))),
      )
      renderRoutes(routes, '/assets/a1', fakeAuth('STAFF'))
      const button = await screen.findByRole('button', { name: 'ดูค่าเต็ม' })

      await userEvent.setup().dblClick(button)
      answer(jsonResponse({ licenseKey: 'KEY-1' }))

      expect(await screen.findByText('KEY-1')).toBeInTheDocument()
      expect(reveal).toHaveBeenCalledOnce()
    })

    it('is changed in its own dialog with the version on screen', async () => {
      const fetchMock = renderDetail('STAFF', software, licenseApi)
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: 'เปลี่ยน' }))
      const dialog = within(screen.getByRole('dialog'))
      const input = dialog.getByLabelText('License Key ใหม่')
      expect(input).toHaveAttribute('type', 'password')
      await user.type(input, 'NEW-KEY')
      await user.click(dialog.getByRole('button', { name: 'บันทึก' }))

      await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
      const [, init] = calls(fetchMock, KEY_PATH)[0]
      expect(JSON.parse(String(init!.body))).toEqual({ licenseKey: 'NEW-KEY', rowVersion: 1 })
    })

    it('needs a value before it can be changed', async () => {
      const fetchMock = renderDetail('STAFF', software, licenseApi)
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: 'เปลี่ยน' }))
      await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'บันทึก' }))

      expect(await screen.findByText('กรุณาระบุ License Key')).toBeInTheDocument()
      expect(calls(fetchMock, KEY_PATH)).toHaveLength(0)
    })

    it('tells the user when someone else changed the asset first', async () => {
      renderDetail('STAFF', software, (path, init) =>
        path === KEY_PATH && init.method === 'PUT' ? problem(409, 'ข้อมูลถูกแก้ไขโดยผู้อื่น กรุณาโหลดใหม่') : undefined,
      )
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: 'เปลี่ยน' }))
      const dialog = within(screen.getByRole('dialog'))
      await user.type(dialog.getByLabelText('License Key ใหม่'), 'NEW-KEY')
      await user.click(dialog.getByRole('button', { name: 'บันทึก' }))

      expect(await screen.findByText('ข้อมูลถูกแก้ไขโดยผู้อื่น กรุณาโหลดใหม่')).toBeInTheDocument()
    })

    it('is cleared only after confirming', async () => {
      const fetchMock = renderDetail('STAFF', software, licenseApi)
      const user = userEvent.setup()

      await user.click(await screen.findByRole('button', { name: 'ล้าง' }))
      expect(calls(fetchMock, KEY_PATH)).toHaveLength(0)
      await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'ล้าง License Key' }))

      await waitFor(() => expect(calls(fetchMock, KEY_PATH)).toHaveLength(1))
      expect(JSON.parse(String(calls(fetchMock, KEY_PATH)[0][1]!.body))).toEqual({ licenseKey: null, rowVersion: 1 })
    })

    it('can be added to software that has none', async () => {
      renderDetail('STAFF', { ...software, hasLicenseKey: false }, licenseApi)

      expect(await screen.findByRole('button', { name: 'เพิ่ม' })).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'ดูค่าเต็ม' })).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'ล้าง' })).not.toBeInTheDocument()
    })

    it('can be read but not changed on a disposed asset', async () => {
      renderDetail('STAFF', { ...software, status: 'DISPOSED' }, licenseApi)

      expect(await screen.findByRole('button', { name: 'ดูค่าเต็ม' })).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'เปลี่ยน' })).not.toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'ล้าง' })).not.toBeInTheDocument()
    })

    it('is not offered for hardware without a key', async () => {
      renderDetail('STAFF')
      await screen.findByText('4CE509C1PX')

      expect(screen.queryByText('License Key')).not.toBeInTheDocument()
    })

    it('stays visible on hardware that has a key, so it is not hidden from staff', async () => {
      renderDetail('STAFF', { ...asset, hasLicenseKey: true }, licenseApi)

      expect(await screen.findByText(MASK)).toBeInTheDocument()
    })
  })

  it('encodes origin + /a/ + code in the QR', async () => {
    renderDetail('STAFF')

    const qr = await screen.findByTestId('qr')

    expect(qr).toHaveAttribute('data-value', `${window.location.origin}/a/IT-000001`)
  })

  it('draws the QR with a white quiet zone so it scans on a dark page too', async () => {
    renderDetail('STAFF')

    const qr = await screen.findByTestId('qr')

    expect(Number(qr.getAttribute('data-margin'))).toBeGreaterThanOrEqual(2)
    expect(qr).toHaveAttribute('data-bg', '#ffffff')
  })

  it('reports an asset that does not exist', async () => {
    mockFetch(() => problem(404, 'ไม่พบข้อมูล'))
    renderRoutes(routes, '/assets/a1', fakeAuth('STAFF'))

    expect(await screen.findByText('ไม่พบทรัพย์สิน')).toBeInTheDocument()
  })
})
