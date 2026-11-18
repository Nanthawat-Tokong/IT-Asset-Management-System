import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderPage, type FetchHandler } from '../../test/helpers'
import type { LoanRequestDto } from '../../types/api'
import { MyAssetsPage } from './MyAssetsPage'

const asset = {
  id: 'a1', assetCode: 'IT-000001', govAssetNo: null, categoryName: 'โน้ตบุ๊ก', brand: 'Dell', model: 'Latitude',
  serialNumber: null, status: 'IN_USE', locationName: 'ห้องไอที', departmentName: null, holderName: 'ฉัน', warrantyEnd: null,
}

const loan = (over: Partial<LoanRequestDto>): LoanRequestDto => ({
  id: 'r1', requesterName: 'ฉัน', categoryId: 'c1', categoryName: 'โน้ตบุ๊ก', assetCode: null, purpose: 'อบรม',
  startDate: '2026-12-01', dueDate: '2026-12-05', status: 'PENDING', decisionNote: null, decidedAt: null, returnedAt: null,
  createdAt: '2026-11-18T00:00:00Z', ...over,
})

function render(requests: LoanRequestDto[], extra?: FetchHandler) {
  const fetchMock = mockFetch((path, init) => {
    const special = extra?.(path, init)
    if (special) return special
    if (path.startsWith('/api/v1/me/assets')) return jsonResponse({ items: [asset], page: 1, pageSize: 20, total: 1 })
    if (path.startsWith('/api/v1/me/requests')) return jsonResponse({ items: requests, page: 1, pageSize: 50, total: requests.length })
    if (path.startsWith('/api/v1/me/maintenance')) {
      return jsonResponse({
        items: [{ id: 'm1', assetCode: 'IT-000001', assetName: 'Dell Latitude', symptom: 'จอแตก', status: 'IN_PROGRESS', resolution: null, reportedAt: '2026-11-18T00:00:00Z', resolvedAt: null }],
        page: 1, pageSize: 50, total: 1,
      })
    }
    if (path.startsWith('/api/v1/categories')) {
      return jsonResponse({
        items: [
          { id: 'c1', code: 'NB', name: 'โน้ตบุ๊ก', kind: 'HARDWARE', isActive: true },
          { id: 'c2', code: 'SW', name: 'ซอฟต์แวร์', kind: 'SOFTWARE', isActive: true },
        ],
        page: 1, pageSize: 500, total: 2,
      })
    }
    return undefined
  })
  renderPage(<MyAssetsPage />, '/', fakeAuth('USER'))
  return fetchMock
}

describe('My assets: requests and repairs', () => {
  it('shows request status, the reject reason and the repair status', async () => {
    render([loan({}), loan({ id: 'r2', status: 'REJECTED', decisionNote: 'ไม่มีเครื่องว่าง' }), loan({ id: 'r3', status: 'APPROVED', assetCode: 'IT-000009' })])

    expect(await screen.findByText('รออนุมัติ')).toBeInTheDocument()
    expect(screen.getByText('เหตุผล: ไม่มีเครื่องว่าง')).toBeInTheDocument()
    expect(screen.getByText('เครื่อง: IT-000009')).toBeInTheDocument()
    expect(await screen.findByText('จอแตก')).toBeInTheDocument()
    expect(screen.getByText('กำลังซ่อม')).toBeInTheDocument()
  })

  it('cancels only a pending request', async () => {
    const fetchMock = render([loan({}), loan({ id: 'r2', status: 'APPROVED' })], (path, init) =>
      path === '/api/v1/loan-requests/r1/cancel' && init.method === 'POST' ? jsonResponse(loan({ status: 'CANCELLED' })) : undefined,
    )

    const button = await screen.findByRole('button', { name: 'ยกเลิกคำขอ' })
    expect(screen.getAllByRole('button', { name: 'ยกเลิกคำขอ' })).toHaveLength(1)
    await userEvent.setup().click(button)

    await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => String(url).endsWith('/r1/cancel'))).toBe(true))
  })

  it('sends a loan request for a hardware category', async () => {
    const fetchMock = render([], (path, init) =>
      path === '/api/v1/loan-requests' && init.method === 'POST' ? jsonResponse(loan({}), 201) : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'ขอยืมอุปกรณ์' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByRole('button', { name: 'ส่งคำขอ' })).toBeDisabled()
    expect(within(dialog).queryByRole('option', { name: 'ซอฟต์แวร์' })).not.toBeInTheDocument()
    await user.selectOptions(await within(dialog).findByLabelText(/ประเภทที่ต้องการ/), 'c1')
    await user.type(within(dialog).getByLabelText(/วัตถุประสงค์/), 'อบรม')
    await user.click(within(dialog).getByRole('button', { name: 'ส่งคำขอ' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url) === '/api/v1/loan-requests')!
      expect(JSON.parse(String(call[1]?.body))).toMatchObject({ categoryId: 'c1', purpose: 'อบรม' })
    })
  })

  it('stops a loan whose return date is before the start date', async () => {
    render([])
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'ขอยืมอุปกรณ์' }))
    const dialog = await screen.findByRole('dialog')
    await user.selectOptions(await within(dialog).findByLabelText(/ประเภทที่ต้องการ/), 'c1')
    await user.type(within(dialog).getByLabelText(/วัตถุประสงค์/), 'อบรม')
    const start = within(dialog).getByLabelText(/วันที่ยืม/)
    await user.clear(start)
    await user.type(start, '2099-05-10')
    const due = within(dialog).getByLabelText(/วันที่คืน/)
    await user.clear(due)
    await user.type(due, '2099-05-01')

    expect(await within(dialog).findByText('วันที่คืนต้องไม่ก่อนวันที่ยืม')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'ส่งคำขอ' })).toBeDisabled()
  })

  it('reports a repair for a held asset and shows the server refusal', async () => {
    const fetchMock = render([], (path, init) =>
      path === '/api/v1/maintenance' && init.method === 'POST' ? problem(409, 'ข้อมูลซ้ำกับที่มีอยู่แล้ว') : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'แจ้งซ่อม' }))
    const dialog = await screen.findByRole('dialog')
    await user.type(within(dialog).getByLabelText(/อาการ/), 'เปิดไม่ติด')
    await user.click(within(dialog).getByRole('button', { name: 'ส่งคำขอ' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url) === '/api/v1/maintenance')!
      expect(JSON.parse(String(call[1]?.body))).toEqual({ assetId: 'a1', symptom: 'เปิดไม่ติด' })
    })
    expect(await screen.findByText('ข้อมูลซ้ำกับที่มีอยู่แล้ว')).toBeInTheDocument()
  })
})
