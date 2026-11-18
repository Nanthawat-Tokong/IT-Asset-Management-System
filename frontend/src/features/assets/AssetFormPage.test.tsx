import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, mockFetch, problem, renderRoutes, type FetchHandler } from '../../test/helpers'
import type { AssetDetailDto, ParseQrResponse } from '../../types/api'
import { CHRISTIAN_YEAR_MESSAGE } from '../masterdata/schemas'
import { AssetFormPage } from './AssetFormPage'

const CONFLICT = 'ข้อมูลถูกแก้ไขโดยผู้อื่น กรุณาโหลดใหม่'

const categories = [
  { id: 'c1', code: 'PC', name: 'คอมพิวเตอร์', kind: 'HARDWARE', govCodePrefix: '7440-001', usefulLifeYears: 3, maintenanceIntervalMonths: null, isActive: true },
  { id: 'c2', code: 'SW', name: 'ซอฟต์แวร์', kind: 'SOFTWARE', govCodePrefix: null, usefulLifeYears: 3, maintenanceIntervalMonths: null, isActive: true },
]
const locations = [{ id: 'l1', code: 'L1', name: 'ห้องไอที', building: null, floor: null, room: null, isActive: true }]

const asset: AssetDetailDto = {
  id: 'a1',
  assetCode: 'IT-000001',
  govAssetNo: null,
  categoryId: 'c1',
  categoryName: 'คอมพิวเตอร์',
  categoryKind: 'HARDWARE',
  brand: 'HP',
  model: 'ProDesk',
  spec: null,
  serialNumber: 'ABC',
  purchaseDate: null,
  purchasePrice: null,
  vendorId: null,
  vendorName: null,
  vendorServiceDeskPhone: null,
  contractId: null,
  contractNo: null,
  warrantyStart: null,
  warrantyEnd: null,
  hasLicenseKey: false,
  licenseExpiry: null,
  locationId: 'l1',
  locationName: 'ห้องไอที',
  departmentId: null,
  departmentName: null,
  holderUserId: null,
  holderName: null,
  status: 'SPARE',
  nextMaintenanceDate: null,
  qrRaw: null,
  notes: null,
  rowVersion: 7,
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
}

const qrResponse: ParseQrResponse = {
  parsed: {
    systemAssetCode: null,
    serialNumber: '4CE509C1PX',
    brand: 'HP',
    model: 'ProDesk 400 G9',
    warrantyStart: '2025-04-01',
    warrantyEnd: '2028-03-31',
    contractNo: null,
    vendorName: 'บริษัท ใหม่ จำกัด',
    vendorCode: 'NEW-1',
    serviceDeskPhone: '02-111-2222',
    departmentName: null,
    specExtras: null,
    unreadWarranty: null,
    hasLicenseKey: false,
    isRecognized: true,
  },
  vendorId: null,
  contractId: null,
  departmentId: null,
  existingAsset: null,
  redactedText: 'ข้อความ QR',
}

function list(items: unknown[]) {
  return jsonResponse({ items, page: 1, pageSize: 500, total: items.length })
}

function stubApi(extra?: FetchHandler) {
  return mockFetch((path, init) => {
    const special = extra?.(path, init)
    if (special) return special
    if (path.startsWith('/api/v1/categories')) return list(categories)
    if (path.startsWith('/api/v1/locations')) return list(locations)
    if (path.startsWith('/api/v1/departments')) return list([])
    if (path.startsWith('/api/v1/vendors')) return list([])
    if (path.startsWith('/api/v1/contracts')) return list([])
    if (path === '/api/v1/assets/a1') return jsonResponse(asset)
    return undefined
  })
}

const routes = [
  { path: '/assets/new', element: <AssetFormPage /> },
  { path: '/assets/:id/edit', element: <AssetFormPage /> },
  { path: '/assets/:id', element: <div>หน้ารายละเอียด</div> },
]

async function pasteQr(text: string) {
  const user = userEvent.setup()
  await user.click(await screen.findByRole('button', { name: 'สแกน QR' }))
  await user.click(screen.getByRole('tab', { name: 'วางข้อความ' }))
  await user.click(screen.getByLabelText('ข้อความจาก QR'))
  await user.paste(text)
  await user.click(screen.getByRole('button', { name: 'ใช้ข้อความนี้' }))
}

async function chooseOption(label: string, value: string) {
  const select = screen.getByLabelText(label)
  await screen.findByRole('option', { name: (_name, element) => (element as HTMLOptionElement).value === value })
  await userEvent.setup().selectOptions(select, value)
}

describe('AssetFormPage', () => {
  it('shows license fields only for SOFTWARE categories', async () => {
    stubApi()
    renderRoutes(routes, '/assets/new')
    await screen.findByRole('option', { name: 'ซอฟต์แวร์' })
    expect(screen.queryByLabelText('License Key')).not.toBeInTheDocument()

    await chooseOption('ประเภท', 'c2')
    expect(screen.getByLabelText('License Key')).toBeInTheDocument()

    await chooseOption('ประเภท', 'c1')
    expect(screen.queryByLabelText('License Key')).not.toBeInTheDocument()
  })

  describe('license key', () => {
    const STICKER = 'ยี่ห้อ/รุ่น: Microsoft Office\nLicense Key: SECRET-FROM-QR'
    const MASKED_STICKER = 'ยี่ห้อ/รุ่น: Microsoft Office\nLicense Key: ***'

    const qrWithKey: ParseQrResponse = {
      ...qrResponse,
      parsed: { ...qrResponse.parsed, hasLicenseKey: true, vendorName: null, vendorCode: null },
      redactedText: MASKED_STICKER,
    }

    function postedBody(fetchMock: ReturnType<typeof stubApi>) {
      return JSON.parse(String(fetchMock.mock.calls.find(([url, init]) => url === '/api/v1/assets' && init?.method === 'POST')![1]!.body))
    }

    async function fillRequiredFields() {
      await chooseOption('ประเภท', 'c2')
      await chooseOption('สถานที่', 'l1')
      await waitFor(() => expect(screen.getByLabelText('ยี่ห้อ')).toHaveValue('HP'))
    }

    it('is typed into a hidden field when creating', async () => {
      stubApi()
      renderRoutes(routes, '/assets/new')
      await chooseOption('ประเภท', 'c2')

      const input = screen.getByLabelText('License Key')

      expect(input).toHaveAttribute('type', 'password')
      expect(input).toHaveAttribute('autocomplete', 'new-password')
    })

    it('is not part of the edit form, and saving does not send it', async () => {
      const fetchMock = stubApi((path, init) => {
        if (path !== '/api/v1/assets/a1') return undefined
        return jsonResponse({ ...asset, categoryId: 'c2', categoryKind: 'SOFTWARE', hasLicenseKey: init.method === 'PUT' ? true : true })
      })
      const { router } = renderRoutes(routes, '/assets/a1/edit')
      await screen.findByDisplayValue('ProDesk')
      await waitFor(() => expect(screen.getByLabelText('ประเภท')).toHaveValue('c2'))

      expect(screen.queryByLabelText('License Key')).not.toBeInTheDocument()
      expect(screen.getByLabelText('วันหมดอายุไลเซนส์')).toBeInTheDocument()

      await userEvent.setup().click(screen.getByRole('button', { name: 'บันทึก' }))
      await waitFor(() => expect(router.state.location.pathname).toBe('/assets/a1'))
      const body = JSON.parse(String(fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')![1]!.body))
      expect(body).not.toHaveProperty('licenseKey')
    })

    it('never appears on screen after scanning a sticker that holds one', async () => {
      stubApi((path) => (path === '/api/v1/assets/parse-qr' ? jsonResponse(qrWithKey) : undefined))
      renderRoutes(routes, '/assets/new')

      await pasteQr(STICKER)

      expect(await screen.findByText(/ระบบจะเข้ารหัส/)).toBeInTheDocument()
      expect(document.body.textContent).not.toContain('SECRET-FROM-QR')
      expect(screen.getByText(/License Key: \*\*\*/)).toBeInTheDocument()
    })

    it('reaches the server once with the asset, so it can be encrypted there', async () => {
      const fetchMock = stubApi((path, init) => {
        if (path === '/api/v1/assets/parse-qr') return jsonResponse(qrWithKey)
        return path === '/api/v1/assets' && init.method === 'POST' ? jsonResponse(asset, 201) : undefined
      })
      const { router } = renderRoutes(routes, '/assets/new')
      await pasteQr(STICKER)
      await fillRequiredFields()

      await userEvent.setup().click(screen.getByRole('button', { name: 'บันทึก' }))

      await waitFor(() => expect(router.state.location.pathname).toBe('/assets/a1'))
      expect(postedBody(fetchMock)).toMatchObject({ qrRaw: STICKER, licenseKey: null })
    })

    it('sends the masked text when the sticker holds no key', async () => {
      const fetchMock = stubApi((path, init) => {
        if (path === '/api/v1/assets/parse-qr') return jsonResponse({ ...qrResponse, redactedText: 'ข้อความ QR' })
        return path === '/api/v1/assets' && init.method === 'POST' ? jsonResponse(asset, 201) : undefined
      })
      const { router } = renderRoutes(routes, '/assets/new')
      await pasteQr('ข้อความ QR')
      await fillRequiredFields()

      await userEvent.setup().click(screen.getByRole('button', { name: 'บันทึก' }))

      await waitFor(() => expect(router.state.location.pathname).toBe('/assets/a1'))
      expect(postedBody(fetchMock).qrRaw).toBe('ข้อความ QR')
    })

    it('is not sent when scanning while editing', async () => {
      const fetchMock = stubApi((path, init) => {
        if (path === '/api/v1/assets/parse-qr') return jsonResponse(qrWithKey)
        return path === '/api/v1/assets/a1' && init.method === 'PUT' ? jsonResponse(asset) : undefined
      })
      const { router } = renderRoutes(routes, '/assets/a1/edit')
      await screen.findByDisplayValue('ProDesk')
      await pasteQr(STICKER)
      expect(await screen.findByText(/หน้ารายละเอียด/)).toBeInTheDocument()

      await userEvent.setup().click(screen.getByRole('button', { name: 'บันทึก' }))

      await waitFor(() => expect(router.state.location.pathname).toBe('/assets/a1'))
      const body = String(fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')![1]!.body)
      expect(body).not.toContain('SECRET-FROM-QR')
      expect(JSON.parse(body).qrRaw).toBe(MASKED_STICKER)
    })
  })

  it('offers a labelled holder search only for assets in use', async () => {
    stubApi()
    renderRoutes(routes, '/assets/new')
    await screen.findByRole('option', { name: 'ซอฟต์แวร์' })
    expect(screen.queryByLabelText('ผู้ถือ')).not.toBeInTheDocument()

    await userEvent.setup().selectOptions(screen.getByLabelText('สถานะ'), 'IN_USE')

    expect(screen.getByLabelText('ผู้ถือ')).toBeInTheDocument()
  })

  it('edit mode hides status, location, department and holder', async () => {
    stubApi()
    renderRoutes(routes, '/assets/a1/edit')

    expect(await screen.findByDisplayValue('ProDesk')).toBeInTheDocument()
    for (const label of ['สถานะ', 'สถานที่', 'หน่วยงาน', 'ผู้ถือ']) {
      expect(screen.queryByLabelText(label)).not.toBeInTheDocument()
    }
  })

  it('shows the saved category once the options have loaded', async () => {
    stubApi()
    renderRoutes(routes, '/assets/a1/edit')
    await screen.findByDisplayValue('ProDesk')

    await waitFor(() => expect(screen.getByLabelText('ประเภท')).toHaveValue('c1'))
  })

  it('creates an asset with empty values sent as null', async () => {
    const fetchMock = stubApi((path, init) =>
      path === '/api/v1/assets' && init.method === 'POST' ? jsonResponse(asset, 201) : undefined,
    )
    const user = userEvent.setup()
    const { router } = renderRoutes(routes, '/assets/new')
    await chooseOption('ประเภท', 'c1')
    await chooseOption('สถานที่', 'l1')
    await user.type(screen.getByLabelText('ยี่ห้อ'), 'HP')
    await user.type(screen.getByLabelText('รุ่น'), 'ProDesk')
    await user.type(screen.getByLabelText('ราคาจัดซื้อ (บาท)'), '25000.50')

    await user.click(screen.getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/assets/a1'))
    const body = JSON.parse(String(fetchMock.mock.calls.find(([, init]) => init?.method === 'POST')![1]!.body))
    expect(body).toMatchObject({
      categoryId: 'c1',
      locationId: 'l1',
      brand: 'HP',
      purchasePrice: 25000.5,
      serialNumber: null,
      holderUserId: null,
      status: 'SPARE',
    })
  })

  it('requires category, location, brand and model', async () => {
    stubApi()
    renderRoutes(routes, '/assets/new')
    await screen.findByRole('option', { name: 'ซอฟต์แวร์' })

    await userEvent.setup().click(screen.getByRole('button', { name: 'บันทึก' }))

    expect(await screen.findByText('กรุณาเลือกประเภท')).toBeInTheDocument()
    expect(screen.getByText('กรุณาเลือกสถานที่')).toBeInTheDocument()
    expect(screen.getByText('กรุณากรอกยี่ห้อ')).toBeInTheDocument()
    expect(screen.getByText('กรุณากรอกรุ่น')).toBeInTheDocument()
  })

  it('refuses a Buddhist year in a date field before sending', async () => {
    const fetchMock = stubApi()
    const user = userEvent.setup()
    renderRoutes(routes, '/assets/new')
    await chooseOption('ประเภท', 'c1')
    await chooseOption('สถานที่', 'l1')
    await user.type(screen.getByLabelText('ยี่ห้อ'), 'HP')
    await user.type(screen.getByLabelText('รุ่น'), 'ProDesk')
    fireEvent.change(screen.getByLabelText('วันที่จัดซื้อ'), { target: { value: '2568-04-01' } })

    await user.click(screen.getByRole('button', { name: 'บันทึก' }))

    expect(await screen.findByText(CHRISTIAN_YEAR_MESSAGE)).toBeInTheDocument()
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(false)
  })

  it('shows under the purchase date why a number cannot be proposed', async () => {
    stubApi((path) =>
      path.startsWith('/api/v1/assets/gov-asset-no/next')
        ? problem(400, 'ข้อมูลไม่ถูกต้อง', { purchaseDate: [CHRISTIAN_YEAR_MESSAGE] })
        : undefined,
    )
    renderRoutes(routes, '/assets/new')
    await chooseOption('ประเภท', 'c1')

    await userEvent.setup().click(screen.getByRole('button', { name: 'เสนอเลขอัตโนมัติ' }))

    expect(await screen.findByText(CHRISTIAN_YEAR_MESSAGE)).toBeInTheDocument()
  })

  it('fills the form from pasted QR text and offers to create the vendor', async () => {
    const fetchMock = stubApi((path, init) => {
      if (path === '/api/v1/assets/parse-qr') return jsonResponse(qrResponse)
      if (path === '/api/v1/vendors' && init.method === 'POST') {
        return jsonResponse({ id: 'v9', name: 'บริษัท ใหม่ จำกัด', vendorCode: 'NEW-1', serviceDeskPhone: '02-111-2222', email: null, contactNote: null }, 201)
      }
      return undefined
    })
    renderRoutes(routes, '/assets/new')

    await pasteQr('ข้อความ QR')

    expect(await screen.findByDisplayValue('4CE509C1PX')).toBeInTheDocument()
    expect(screen.getByLabelText('ยี่ห้อ')).toHaveValue('HP')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

    await userEvent.setup().click(screen.getByRole('button', { name: 'สร้างผู้ขายจาก QR' }))

    await waitFor(() => expect(screen.queryByRole('button', { name: 'สร้างผู้ขายจาก QR' })).not.toBeInTheDocument())
    const body = JSON.parse(String(fetchMock.mock.calls.find(([url, init]) => url === '/api/v1/vendors' && init?.method === 'POST')![1]!.body))
    expect(body).toMatchObject({ name: 'บริษัท ใหม่ จำกัด', vendorCode: 'NEW-1', serviceDeskPhone: '02-111-2222' })
  })

  it('explains why a contract cannot be created without dates', async () => {
    stubApi((path) =>
      path === '/api/v1/assets/parse-qr'
        ? jsonResponse({
            ...qrResponse,
            vendorId: 'v1',
            parsed: { ...qrResponse.parsed, contractNo: 'C-1', warrantyStart: null, warrantyEnd: null },
          })
        : undefined,
    )
    renderRoutes(routes, '/assets/new')

    await pasteQr('ข้อความ QR')

    expect(await screen.findByRole('button', { name: 'สร้างสัญญาจาก QR' })).toBeDisabled()
    expect(screen.getByText('QR ไม่มีวันเริ่มและวันสิ้นสุด')).toBeInTheDocument()
  })

  it('shows the raw text when the QR is not understood', async () => {
    stubApi((path) =>
      path === '/api/v1/assets/parse-qr'
        ? jsonResponse({
            parsed: { ...qrResponse.parsed, serialNumber: null, brand: null, model: null, warrantyStart: null, warrantyEnd: null, vendorName: null, vendorCode: null, serviceDeskPhone: null, isRecognized: false },
            vendorId: null,
            contractId: null,
            departmentId: null,
            existingAsset: null,
            redactedText: 'ABC-UNKNOWN-FORMAT',
          })
        : undefined,
    )
    renderRoutes(routes, '/assets/new')

    await pasteQr('ABC-UNKNOWN-FORMAT')

    const notices = within(await screen.findByRole('list', { name: 'ผลการอ่าน QR' }))
    expect(notices.getByText('ABC-UNKNOWN-FORMAT')).toBeInTheDocument()
    expect(notices.getByText(/กรุณาตรวจสอบข้อความและกรอกข้อมูลเอง/)).toBeInTheDocument()
  })

  it('links to the asset that already has this QR', async () => {
    stubApi((path) =>
      path === '/api/v1/assets/parse-qr'
        ? jsonResponse({ ...qrResponse, existingAsset: { id: 'a1', assetCode: 'IT-000001' } })
        : undefined,
    )
    renderRoutes(routes, '/assets/new')

    await pasteQr('ข้อความ QR')

    expect(await screen.findByRole('link', { name: 'เปิดทรัพย์สินเดิม' })).toHaveAttribute('href', '/assets/a1')
  })

  it('proposes a government asset number', async () => {
    stubApi((path) =>
      path.startsWith('/api/v1/assets/gov-asset-no/next') ? jsonResponse({ proposal: '7440-001-0004/68' }) : undefined,
    )
    renderRoutes(routes, '/assets/new')
    await chooseOption('ประเภท', 'c1')

    await userEvent.setup().click(screen.getByRole('button', { name: 'เสนอเลขอัตโนมัติ' }))

    expect(await screen.findByDisplayValue('7440-001-0004/68')).toBeInTheDocument()
  })

  it('saves the version it was loaded from when a newer one arrives in the background', async () => {
    let current = asset
    const fetchMock = stubApi((path) => (path === '/api/v1/assets/a1' ? jsonResponse(current) : undefined))
    const { router, queryClient } = renderRoutes(routes, '/assets/a1/edit')
    await screen.findByDisplayValue('ProDesk')

    current = { ...asset, model: 'รุ่นของคนอื่น', rowVersion: 8 }
    await act(() => queryClient.invalidateQueries())
    await userEvent.setup().click(screen.getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/assets/a1'))
    const body = JSON.parse(String(fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')![1]!.body))
    expect(body).toMatchObject({ model: 'ProDesk', rowVersion: 7 })
  })

  it('sends rowVersion and offers reload on a conflict', async () => {
    let conflict = true
    const fetchMock = stubApi((path, init) => {
      if (path === '/api/v1/assets/a1' && init.method === 'PUT') return problem(409, CONFLICT)
      if (path === '/api/v1/assets/a1' && !conflict) return jsonResponse({ ...asset, model: 'รุ่นล่าสุด', rowVersion: 8 })
      return undefined
    })
    const user = userEvent.setup()
    renderRoutes(routes, '/assets/a1/edit')
    await screen.findByDisplayValue('ProDesk')

    await user.click(screen.getByRole('button', { name: 'บันทึก' }))

    expect(await screen.findByText(CONFLICT)).toBeInTheDocument()
    const body = JSON.parse(String(fetchMock.mock.calls.find(([, init]) => init?.method === 'PUT')![1]!.body))
    expect(body.rowVersion).toBe(7)

    conflict = false
    await user.click(screen.getByRole('button', { name: 'โหลดใหม่' }))

    expect(await screen.findByDisplayValue('รุ่นล่าสุด')).toBeInTheDocument()
  })
})
