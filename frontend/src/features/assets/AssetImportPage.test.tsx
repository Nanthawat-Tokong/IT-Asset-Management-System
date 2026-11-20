import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, renderRoutes } from '../../test/helpers'
import { AssetImportPage } from './AssetImportPage'

const file = new File(['xlsx'], 'assets.xlsx', { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' })

const withErrors = {
  dryRun: true,
  total: 2,
  imported: 0,
  rows: [
    { row: 2, assetCode: null, errors: {} },
    { row: 3, assetCode: null, errors: { ประเภท: ['ไม่พบประเภทนี้'], 'Serial Number': ['ซ้ำกับแถวที่ 2'] } },
  ],
}
const clean = { dryRun: true, total: 2, imported: 0, rows: [{ row: 2, assetCode: null, errors: {} }, { row: 3, assetCode: null, errors: {} }] }
const imported = {
  dryRun: false,
  total: 2,
  imported: 2,
  rows: [{ row: 2, assetCode: 'IT-000101', errors: {} }, { row: 3, assetCode: 'IT-000102', errors: {} }],
}

beforeEach(() => {
  vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:x'), revokeObjectURL: vi.fn() }))
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
})
afterEach(() => vi.restoreAllMocks())

function render(onImport: (dryRun: boolean, body: FormData) => Response) {
  const fetchMock = mockFetch((path, init) => {
    if (path === '/api/v1/assets/import/template') return new Response(new Blob(['x']), { status: 200 })
    if (path.startsWith('/api/v1/assets/import?')) return onImport(path.includes('dryRun=true'), init.body as FormData)
    if (path.startsWith('/api/v1/notifications')) return jsonResponse({ count: 0 })
    return undefined
  })
  renderRoutes([{ path: '/assets/import', element: <AssetImportPage /> }], '/assets/import', fakeAuth('STAFF'))
  return fetchMock
}

describe('AssetImportPage', () => {
  it('downloads the template', async () => {
    const fetchMock = render(() => jsonResponse(clean))

    await userEvent.setup().click(screen.getByRole('button', { name: 'ดาวน์โหลดแม่แบบ' }))

    await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => String(url) === '/api/v1/assets/import/template')).toBe(true))
  })

  it('checks the file first and lists each problem by row and column, without importing', async () => {
    const fetchMock = render((dryRun) => jsonResponse(dryRun ? withErrors : imported))
    const user = userEvent.setup()

    await user.upload(screen.getByLabelText('ไฟล์ Excel'), file)
    await user.click(screen.getByRole('button', { name: 'ตรวจสอบไฟล์' }))

    const table = await screen.findByRole('table')
    expect(within(table).getByText('3')).toBeInTheDocument()
    expect(within(table).getByText(/ไม่พบประเภทนี้/)).toBeInTheDocument()
    expect(within(table).getByText(/ซ้ำกับแถวที่ 2/)).toBeInTheDocument()
    expect(screen.getByText(/พบปัญหา 1 แถว จาก 2 แถว/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /นำเข้า 2 รายการ/ })).not.toBeInTheDocument()
    const sent = fetchMock.mock.calls.find(([url]) => String(url).startsWith('/api/v1/assets/import?'))!
    expect((sent[1]!.body as FormData).get('file')).toBeInstanceOf(File)
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes('dryRun=false'))).toBe(false)
  })

  it('imports a clean file after the check and shows the new asset codes', async () => {
    render((dryRun) => jsonResponse(dryRun ? clean : imported))
    const user = userEvent.setup()

    await user.upload(screen.getByLabelText('ไฟล์ Excel'), file)
    await user.click(screen.getByRole('button', { name: 'ตรวจสอบไฟล์' }))
    await user.click(await screen.findByRole('button', { name: 'นำเข้า 2 รายการ' }))

    expect(await screen.findByText(/นำเข้าแล้ว 2 รายการ/)).toBeInTheDocument()
    expect(screen.getByText('IT-000101')).toBeInTheDocument()
    expect(screen.getByText('IT-000102')).toBeInTheDocument()
  })
})
