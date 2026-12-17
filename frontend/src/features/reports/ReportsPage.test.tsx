import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes } from '../../test/helpers'
import { ReportsPage } from './ReportsPage'

const catalog = [
  { key: 'asset-register', title: 'ทะเบียนทรัพย์สิน', pdfOnly: false },
  { key: 'qr-labels', title: 'ฉลาก QR', pdfOnly: true },
  { key: 'depreciation-summary', title: 'สรุปค่าเสื่อมราคาประจำปีงบประมาณ', pdfOnly: false },
]

const page = { items: [], page: 1, pageSize: 500, total: 0 }

beforeEach(() => {
  vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:x'), revokeObjectURL: vi.fn() }))
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
})
afterEach(() => vi.restoreAllMocks())

function render(reportResponse: () => Response) {
  const fetchMock = mockFetch((path) => {
    if (path === '/api/v1/reports') return jsonResponse(catalog)
    if (path.startsWith('/api/v1/reports/')) return reportResponse()
    if (path.startsWith('/api/v1/categories') || path.startsWith('/api/v1/locations') || path.startsWith('/api/v1/departments')) return jsonResponse(page)
    return undefined
  })
  renderRoutes([{ path: '/reports', element: <ReportsPage /> }], '/reports', fakeAuth('STAFF'))
  return fetchMock
}

describe('ReportsPage', () => {
  it('downloads the chosen report in the chosen format', async () => {
    const fetchMock = render(() => new Response(new Blob(['%PDF']), { status: 200 }))
    const user = userEvent.setup()

    await user.selectOptions(await screen.findByLabelText('เลือกรายงาน'), 'asset-register')
    await user.click(screen.getByRole('button', { name: 'ดาวน์โหลด Excel' }))

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([url]) => String(url).startsWith('/api/v1/reports/asset-register?format=xlsx'))).toBe(true),
    )
  })

  it('offers only PDF for the QR labels', async () => {
    render(() => new Response(new Blob(['x'])))
    const user = userEvent.setup()

    await user.selectOptions(await screen.findByLabelText('เลือกรายงาน'), 'qr-labels')

    expect(screen.getByRole('button', { name: 'ดาวน์โหลด PDF' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'ดาวน์โหลด Excel' })).not.toBeInTheDocument()
  })

  it.each([
    ['a Buddhist year', '2569'],
    ['a Christian year', '2026'],
  ])('sends the fiscal year in the Christian era when it is typed as %s', async (_, typed) => {
    const fetchMock = render(() => new Response(new Blob(['%PDF']), { status: 200 }))
    const user = userEvent.setup()

    await user.selectOptions(await screen.findByLabelText('เลือกรายงาน'), 'depreciation-summary')
    const year = screen.getByLabelText(/ปีงบประมาณ \(พ\.ศ\./)
    await user.type(year, typed)
    await user.click(screen.getByRole('button', { name: 'ดาวน์โหลด PDF' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url).startsWith('/api/v1/reports/depreciation-summary?'))
      expect(new URL(String(call?.[0]), 'http://x').searchParams.get('fiscalYear')).toBe('2026')
    })
  })

  it('tells the user in Thai when the report service is down', async () => {
    render(() => problem(503, 'ระบบรายงานไม่พร้อมใช้งาน'))
    const user = userEvent.setup()

    await user.selectOptions(await screen.findByLabelText('เลือกรายงาน'), 'asset-register')
    await user.click(screen.getByRole('button', { name: 'ดาวน์โหลด PDF' }))

    expect(await screen.findByText('ระบบรายงานไม่พร้อมใช้งาน')).toBeInTheDocument()
  })
})
