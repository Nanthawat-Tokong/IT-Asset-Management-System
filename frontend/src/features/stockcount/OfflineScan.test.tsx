import { act, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes } from '../../test/helpers'
import type { StockCountDto } from '../../types/api'
import { maskLicenseKeys, readQueue } from './offlineQueue'
import { StockCountScanPage } from './StockCountScanPage'

vi.mock('../../components/QrScanDialog', () => ({
  QrScanDialog: ({ open, onResult }: { open: boolean; onResult(text: string): void }) =>
    open ? <button onClick={() => onResult('IT-000001\nProduct Key: ABCDE-12345-FGHIJ-67890-KLMNO')}>จำลองสแกน</button> : null,
}))

const round: StockCountDto = {
  id: 's1', name: 'ตรวจนับประจำปี 2569', fiscalYear: 2569, status: 'OPEN', openedBy: 'u1', openedAt: '2026-11-18T00:00:00Z',
  closedAt: null, total: 10, pending: 6, found: 3, misplaced: 1, missing: 0,
}
const location = { id: 'l1', code: 'L1', name: 'ห้องไอที', building: null, floor: null, room: null, isActive: true }
const found = { outcome: 'FOUND', assetId: 'a1', assetCode: 'IT-000001', assetName: 'HP ProDesk', rawText: 'IT-000001' }

let online = true

beforeEach(() => {
  online = true
  localStorage.clear()
  vi.spyOn(navigator, 'onLine', 'get').mockImplementation(() => online)
})
afterEach(() => vi.restoreAllMocks())

function render(scanResponse: () => Response) {
  const fetchMock = mockFetch((path, init) => {
    if (path.endsWith('/scans') && init.method === 'POST') return scanResponse()
    if (path.startsWith('/api/v1/locations')) return jsonResponse({ items: [location], page: 1, pageSize: 500, total: 1 })
    return jsonResponse(round)
  })
  renderRoutes([{ path: '/stock-counts/:id/scan', element: <StockCountScanPage /> }], '/stock-counts/s1/scan', fakeAuth('STAFF'))
  return fetchMock
}

async function scanOnce() {
  const user = userEvent.setup()
  await user.selectOptions(await screen.findByLabelText(/สถานที่ที่กำลังตรวจ/), 'l1')
  await user.click(screen.getByRole('button', { name: 'สแกน QR' }))
  await user.click(await screen.findByRole('button', { name: 'จำลองสแกน' }))
}

const scanCalls = (fetchMock: ReturnType<typeof mockFetch>) => fetchMock.mock.calls.filter(([url]) => String(url).endsWith('/scans'))

describe('offline stock-count scanning', () => {
  it('keeps a scan made offline, without its licence key, and sends it with its time once back online', async () => {
    online = false
    const fetchMock = render(() => jsonResponse(found))

    await scanOnce()

    expect(await screen.findByText(/รอส่ง 1 รายการ/)).toBeInTheDocument()
    expect(scanCalls(fetchMock)).toHaveLength(0)
    expect(readQueue()[0].text).not.toContain('ABCDE-12345')

    online = true
    await act(async () => {
      window.dispatchEvent(new Event('online'))
    })

    await waitFor(() => expect(scanCalls(fetchMock)).toHaveLength(1))
    const body = JSON.parse(String(scanCalls(fetchMock)[0][1]?.body)) as Record<string, string>
    expect(body.locationId).toBe('l1')
    expect(body.text).not.toContain('ABCDE-12345')
    expect(Number.isNaN(Date.parse(body.scannedAt))).toBe(false)
    await waitFor(() => expect(screen.queryByText(/รอส่ง/)).not.toBeInTheDocument())
    expect(readQueue()).toHaveLength(0)
  })

  it('keeps a scan that could not reach the server', async () => {
    let attempts = 0
    render(() => {
      attempts++
      throw new TypeError('Failed to fetch')
    })

    await scanOnce()

    expect(await screen.findByText(/รอส่ง 1 รายการ/)).toBeInTheDocument()
    expect(attempts).toBe(1)
    expect(readQueue()).toHaveLength(1)
  })

  it('drops a waiting scan the server refuses, and says why', async () => {
    online = false
    render(() => problem(409, 'รอบตรวจนับนี้ปิดแล้ว'))
    await scanOnce()
    await screen.findByText(/รอส่ง 1 รายการ/)

    online = true
    await act(async () => {
      window.dispatchEvent(new Event('online'))
    })

    expect(await screen.findByText(/ส่งไม่สำเร็จ 1 รายการ/)).toBeInTheDocument()
    expect(screen.getByText(/รอบตรวจนับนี้ปิดแล้ว/)).toBeInTheDocument()
    expect(readQueue()).toHaveLength(0)
  })

  it.each([401, 408, 429])('keeps waiting scans when the server answers %i (signed out, timeout, too many requests)', async (status) => {
    online = false
    render(() => problem(status, 'ลองใหม่ภายหลัง'))
    await scanOnce()
    await screen.findByText(/รอส่ง 1 รายการ/)

    online = true
    await act(async () => {
      window.dispatchEvent(new Event('online'))
    })

    await waitFor(() => expect(screen.queryByText(/ส่งไม่สำเร็จ/)).not.toBeInTheDocument())
    expect(readQueue()).toHaveLength(1)
    expect(screen.getByText(/รอส่ง 1 รายการ/)).toBeInTheDocument()
  })

  it('remembers who scanned, and never sends another user\'s waiting scans', async () => {
    localStorage.setItem(
      'itasset.offlineScans.v1',
      JSON.stringify([{ id: 'q1', countId: 's1', text: 'IT-000009', locationId: 'l1', scannedAt: '2026-12-01T00:00:00Z', userId: 'someone-else' }]),
    )
    online = false
    const fetchMock = render(() => jsonResponse(found))
    await scanOnce()

    expect(await screen.findByText(/รอส่ง 1 รายการ/)).toBeInTheDocument()
    expect(readQueue().find((scan) => scan.id !== 'q1')?.userId).toBe('u1')

    online = true
    await act(async () => {
      window.dispatchEvent(new Event('online'))
    })

    await waitFor(() => expect(scanCalls(fetchMock)).toHaveLength(1))
    expect(String(scanCalls(fetchMock)[0][1]?.body)).not.toContain('IT-000009')
    await waitFor(() => expect(readQueue().map((scan) => scan.id)).toEqual(['q1']))
  })
})

describe('maskLicenseKeys', () => {
  it.each([
    ['Product Key: ABCDE-12345-FGHIJ-67890-KLMNO', 'Product Key: ***'],
    ['License No.= 123-456', 'License No.= ***'],
    ['คีย์ผลิตภัณฑ์ : XYZ', 'คีย์ผลิตภัณฑ์ : ***'],
    ['serial key 99-88-77', 'serial key ***'],
    ['SN 5CG1234XYZ\nABCDE-12345-FGHIJ-67890-KLMNO', 'SN 5CG1234XYZ\n***'],
  ])('%s', (text, expected) => {
    expect(maskLicenseKeys(text)).toBe(expected)
  })

  it('leaves ordinary label text alone', () => {
    expect(maskLicenseKeys('IT-000001\nSerial Number: 5CG1234XYZ')).toBe('IT-000001\nSerial Number: 5CG1234XYZ')
  })
})
