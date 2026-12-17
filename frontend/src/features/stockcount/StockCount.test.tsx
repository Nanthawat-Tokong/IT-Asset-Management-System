import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes, type FetchHandler } from '../../test/helpers'
import type { ScanResultDto, StockCountDto } from '../../types/api'
import { StockCountDetailPage } from './StockCountDetailPage'
import { StockCountListPage } from './StockCountListPage'
import { StockCountScanPage } from './StockCountScanPage'

vi.mock('../../components/QrScanDialog', () => ({
  QrScanDialog: ({ open, onResult }: { open: boolean; onResult(text: string): void }) =>
    open ? <button onClick={() => onResult('IT-000001')}>จำลองสแกน</button> : null,
}))

const round: StockCountDto = {
  id: 's1', name: 'ตรวจนับประจำปี 2569', fiscalYear: 2569, status: 'OPEN', openedBy: 'u1', openedAt: '2026-11-18T00:00:00Z',
  closedAt: null, total: 10, pending: 6, found: 3, misplaced: 1, missing: 0,
}
const location = { id: 'l1', code: 'L1', name: 'ห้องไอที', building: null, floor: null, room: null, isActive: true }

function page<T>(items: T[]) {
  return jsonResponse({ items, page: 1, pageSize: 20, total: items.length })
}

describe('StockCountListPage', () => {
  it('lists rounds and opens a new one with a name', async () => {
    const fetchMock = mockFetch((path, init) => {
      if (path === '/api/v1/stock-counts' && init.method === 'POST') return jsonResponse(round, 201)
      if (path.startsWith('/api/v1/stock-counts/s1')) return jsonResponse(round)
      return page([round])
    })
    renderRoutes(
      [
        { path: '/stock-counts', element: <StockCountListPage /> },
        { path: '/stock-counts/:id', element: <p>หน้ารายละเอียด</p> },
      ],
      '/stock-counts',
      fakeAuth('STAFF'),
    )
    const user = userEvent.setup()

    expect(await screen.findByText('4 / 10')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'เปิดรอบตรวจนับ' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByRole('textbox'), 'รอบใหม่')
    await user.click(within(dialog).getByRole('button', { name: 'เปิดรอบ' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([, init]) => init?.method === 'POST')!
      expect(JSON.parse(String(call[1]?.body))).toEqual({ name: 'รอบใหม่' })
    })
    expect(await screen.findByText('หน้ารายละเอียด')).toBeInTheDocument()
  })

  it('shows the server message when a round is already open', async () => {
    mockFetch((path, init) =>
      path === '/api/v1/stock-counts' && init.method === 'POST' ? problem(409, 'มีรอบตรวจนับที่เปิดอยู่แล้ว') : page([]),
    )
    renderRoutes([{ path: '/stock-counts', element: <StockCountListPage /> }], '/stock-counts', fakeAuth('STAFF'))
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'เปิดรอบตรวจนับ' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByRole('textbox'), 'x')
    await user.click(within(dialog).getByRole('button', { name: 'เปิดรอบ' }))

    expect(await screen.findByText('มีรอบตรวจนับที่เปิดอยู่แล้ว')).toBeInTheDocument()
  })
})

describe('StockCountDetailPage', () => {
  function renderDetail(count: StockCountDto, extra?: FetchHandler) {
    const fetchMock = mockFetch((path, init) => {
      const special = extra?.(path, init)
      if (special) return special
      if (path.includes('/items')) return page([])
      return jsonResponse(count)
    })
    renderRoutes([{ path: '/stock-counts/:id', element: <StockCountDetailPage /> }], '/stock-counts/s1', fakeAuth('STAFF'))
    return fetchMock
  }

  it('shows the summary, filters items by result and closes the round after confirming', async () => {
    const fetchMock = renderDetail(round, (path, init) =>
      path === '/api/v1/stock-counts/s1/close' && init.method === 'POST' ? jsonResponse({ ...round, status: 'CLOSED', missing: 6, pending: 0 }) : undefined,
    )
    const user = userEvent.setup()

    expect(await screen.findByText('ยังไม่ตรวจ', { selector: 'dt' })).toBeInTheDocument()
    await user.selectOptions(screen.getByLabelText('กรองตามผล'), 'MISSING')
    await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => String(url).includes('result=MISSING'))).toBe(true))

    await user.click(screen.getByRole('button', { name: 'ปิดรอบ' }))
    const dialog = await screen.findByRole('dialog')
    expect(dialog).toHaveTextContent('6 รายการ')
    await user.click(within(dialog).getByRole('button', { name: 'ปิดรอบ' }))

    await waitFor(() => expect(fetchMock.mock.calls.some(([url, init]) => String(url).endsWith('/close') && init?.method === 'POST')).toBe(true))
  })

  it('links each counted asset code to the asset page', async () => {
    const item = {
      assetId: 'a7', assetCode: 'IT-000007', brand: 'HP', model: 'ProDesk', serialNumber: null, expectedLocationId: 'l1',
      expectedLocationName: 'ห้องไอที', result: 'FOUND' as const, foundLocationId: 'l1', foundLocationName: 'ห้องไอที', scannedAt: null,
    }
    renderDetail(round, (path) => (path.includes('/items') ? page([item]) : undefined))

    expect(await screen.findByRole('link', { name: 'IT-000007' })).toHaveAttribute('href', '/assets/a7')
  })

  it('offers no scan or close for a closed round', async () => {
    renderDetail({ ...round, status: 'CLOSED', closedAt: '2026-11-19T00:00:00Z', pending: 0, missing: 6 })

    expect(await screen.findByRole('button', { name: 'รายงาน PDF' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'ปิดรอบ' })).not.toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'สแกน' })).not.toBeInTheDocument()
  })
})

describe('StockCountScanPage', () => {
  function renderScan(result: ScanResultDto, extra?: FetchHandler) {
    const fetchMock = mockFetch((path, init) => {
      const special = extra?.(path, init)
      if (special) return special
      if (path.endsWith('/scans') && init.method === 'POST') return jsonResponse(result)
      if (path.startsWith('/api/v1/locations')) return page([location])
      if (path.startsWith('/api/v1/assets')) return page([{ id: 'a1', assetCode: 'IT-000001', brand: 'HP', model: 'ProDesk' }])
      return jsonResponse(round)
    })
    renderRoutes([{ path: '/stock-counts/:id/scan', element: <StockCountScanPage /> }], '/stock-counts/s1/scan', fakeAuth('STAFF'))
    return fetchMock
  }

  it('needs a location before scanning and sends the scanned text with it', async () => {
    const fetchMock = renderScan({ outcome: 'FOUND', assetId: 'a1', assetCode: 'IT-000001', assetName: 'HP ProDesk', rawText: 'IT-000001' })
    const user = userEvent.setup()

    const scanButton = await screen.findByRole('button', { name: 'สแกน QR' })
    expect(scanButton).toBeDisabled()
    await user.selectOptions(screen.getByLabelText(/สถานที่ที่กำลังตรวจ/), 'l1')
    await user.click(scanButton)
    await user.click(await screen.findByRole('button', { name: 'จำลองสแกน' }))

    expect(await screen.findByText('พบ — ตรงสถานที่')).toBeInTheDocument()
    const call = fetchMock.mock.calls.find(([url]) => String(url).endsWith('/scans'))!
    expect(JSON.parse(String(call[1]?.body))).toEqual({ text: 'IT-000001', locationId: 'l1' })
  })

  it('shows the raw text and a manual search when the label is unknown', async () => {
    const fetchMock = renderScan({ outcome: 'NOT_FOUND', assetId: null, assetCode: null, assetName: null, rawText: 'ป้ายแปลก 999' })
    const user = userEvent.setup()

    await user.selectOptions(await screen.findByLabelText(/สถานที่ที่กำลังตรวจ/), 'l1')
    await user.click(screen.getByRole('button', { name: 'สแกน QR' }))
    await user.click(await screen.findByRole('button', { name: 'จำลองสแกน' }))

    expect(await screen.findByText('ป้ายแปลก 999')).toBeInTheDocument()
    await user.type(screen.getByLabelText(/ค้นหาเอง/), 'ProDesk')
    await user.click(await screen.findByRole('button', { name: 'บันทึกว่าพบ' }))
    await waitFor(() => {
      const scans = fetchMock.mock.calls.filter(([url]) => String(url).endsWith('/scans'))
      expect(JSON.parse(String(scans[1][1]?.body))).toEqual({ text: 'IT-000001', locationId: 'l1' })
    })
  })

  it('refuses to scan into a closed round', async () => {
    renderScan(
      { outcome: 'FOUND', assetId: null, assetCode: null, assetName: null, rawText: '' },
      (path) => (path === '/api/v1/stock-counts/s1' ? jsonResponse({ ...round, status: 'CLOSED' }) : undefined),
    )

    expect(await screen.findByText(/รอบตรวจนับนี้ปิดแล้ว/)).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'สแกน QR' })).not.toBeInTheDocument()
  })
})
