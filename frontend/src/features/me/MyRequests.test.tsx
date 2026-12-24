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
  createdAt: '2026-11-18T00:00:00Z', handoverToName: null, ...over,
})

function render(requests: LoanRequestDto[], extra?: FetchHandler) {
  const fetchMock = mockFetch((path, init) => {
    const special = extra?.(path, init)
    if (special) return special
    if (path.startsWith('/api/v1/me/assets')) return jsonResponse({ items: [asset], page: 1, pageSize: 20, total: 1 })
    if (path.startsWith('/api/v1/loan-requests/handovers/incoming')) return jsonResponse([])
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

  describe('handing a borrowed asset on to someone else', () => {
    const out = loan({ id: 'r5', status: 'APPROVED', assetCode: 'IT-000009' })
    const sent = (fetchMock: ReturnType<typeof render>, end: string) =>
      fetchMock.mock.calls.find(([url, init]) => String(url).endsWith(end) && init?.method === 'POST')

    it('the borrower picks the person by name and sends the offer', async () => {
      const user = userEvent.setup()
      const fetchMock = render([out], (path, init) => {
        if (path.startsWith('/api/v1/loan-requests/handover-candidates')) {
          return jsonResponse([{ id: 'u2', fullName: 'สมหญิง ยืมต่อ', departmentName: 'ฝ่ายบัญชี' }])
        }
        if (path === '/api/v1/loan-requests/r5/handover' && init.method === 'POST') return jsonResponse({ ...out, handoverToName: 'สมหญิง ยืมต่อ' })
        return undefined
      })

      await user.click(await screen.findByRole('button', { name: 'ส่งต่อให้คนอื่น' }))
      const dialog = screen.getByRole('dialog', { name: 'ส่งต่อ IT-000009' })
      await user.type(within(dialog).getByRole('searchbox', { name: 'ค้นหาชื่อผู้รับ' }), 'สมหญิง')
      await user.click(await within(dialog).findByRole('radio', { name: /สมหญิง ยืมต่อ/ }))
      await user.type(within(dialog).getByLabelText('หมายเหตุ'), 'ใช้ต่อในงานประชุม')
      await user.click(within(dialog).getByRole('button', { name: 'ส่งต่อ' }))

      await waitFor(() => expect(sent(fetchMock, '/r5/handover')).toBeDefined())
      expect(JSON.parse(String(sent(fetchMock, '/r5/handover')![1]!.body))).toEqual({ toUserId: 'u2', note: 'ใช้ต่อในงานประชุม' })
      await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
      await waitFor(() =>
        expect(fetchMock.mock.calls.some(([url]) => decodeURIComponent(String(url)).includes('handover-candidates?q=สมหญิง'))).toBe(true),
      )
    })

    it('needs a person to be chosen', async () => {
      const user = userEvent.setup()
      const fetchMock = render([out], (path) =>
        path.startsWith('/api/v1/loan-requests/handover-candidates') ? jsonResponse([]) : undefined,
      )

      await user.click(await screen.findByRole('button', { name: 'ส่งต่อให้คนอื่น' }))
      await user.click(screen.getByRole('button', { name: 'ส่งต่อ' }))

      expect(await screen.findByText('กรุณาเลือกผู้รับ')).toBeInTheDocument()
      expect(sent(fetchMock, '/r5/handover')).toBeUndefined()
    })

    it('a new search drops the person picked from the old list', async () => {
      const user = userEvent.setup()
      const fetchMock = render([out], (path) => {
        if (!path.startsWith('/api/v1/loan-requests/handover-candidates')) return undefined
        return decodeURIComponent(path).includes('q=สมหญิง')
          ? jsonResponse([{ id: 'u2', fullName: 'สมหญิง ยืมต่อ', departmentName: null }])
          : jsonResponse([{ id: 'u3', fullName: 'สมชาย ใจดี', departmentName: null }])
      })

      await user.click(await screen.findByRole('button', { name: 'ส่งต่อให้คนอื่น' }))
      const dialog = screen.getByRole('dialog', { name: 'ส่งต่อ IT-000009' })
      const search = within(dialog).getByRole('searchbox', { name: 'ค้นหาชื่อผู้รับ' })
      await user.type(search, 'สมหญิง')
      await user.click(await within(dialog).findByRole('radio', { name: /สมหญิง ยืมต่อ/ }))
      await user.clear(search)
      await user.type(search, 'สมชาย')
      await within(dialog).findByRole('radio', { name: /สมชาย ใจดี/ })
      await user.click(within(dialog).getByRole('button', { name: 'ส่งต่อ' }))

      expect(await within(dialog).findByText('กรุณาเลือกผู้รับ')).toBeInTheDocument()
      expect(sent(fetchMock, '/r5/handover')).toBeUndefined()
    })

    it('while waiting, shows who it was offered to and lets the borrower take it back', async () => {
      const user = userEvent.setup()
      const fetchMock = render([{ ...out, handoverToName: 'สมหญิง ยืมต่อ' }], (path, init) =>
        path === '/api/v1/loan-requests/r5/handover/cancel' && init.method === 'POST' ? jsonResponse(out) : undefined,
      )

      expect(await screen.findByText('รอ สมหญิง ยืมต่อ ตอบรับการส่งต่อ')).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'ส่งต่อให้คนอื่น' })).not.toBeInTheDocument()
      await user.click(screen.getByRole('button', { name: 'ยกเลิกการส่งต่อ' }))

      await waitFor(() => expect(sent(fetchMock, '/r5/handover/cancel')).toBeDefined())
    })

    it('the person offered the asset accepts or declines it', async () => {
      const user = userEvent.setup()
      const offer = { loanId: 'r9', fromName: 'สมชาย ยืมก่อน', assetCode: 'IT-000042', categoryName: 'โน้ตบุ๊ก', dueDate: '2027-01-15', note: 'ใช้ต่อได้เลย', offeredAt: '2026-12-23T03:00:00Z' }
      const fetchMock = render([], (path, init) => {
        if (path.startsWith('/api/v1/loan-requests/handovers/incoming')) return jsonResponse([offer])
        if (path.startsWith('/api/v1/loan-requests/r9/handover/') && init.method === 'POST') return jsonResponse(loan({ status: 'APPROVED' }))
        return undefined
      })

      const card = (await screen.findByText(/สมชาย ยืมก่อน ขอส่งต่อ IT-000042 ให้คุณ/)).closest('li')!
      expect(within(card).getByText('ใช้ต่อได้เลย')).toBeInTheDocument()
      expect(within(card).getByText(/คืนภายใน/)).toBeInTheDocument()
      await user.click(within(card).getByRole('button', { name: 'รับ' }))

      await waitFor(() => expect(sent(fetchMock, '/r9/handover/accept')).toBeDefined())
      await user.click(within(card).getByRole('button', { name: 'ไม่รับ' }))
      await waitFor(() => expect(sent(fetchMock, '/r9/handover/decline')).toBeDefined())
    })

    it('a loan handed on reads ส่งต่อแล้ว', async () => {
      render([loan({ id: 'r6', status: 'HANDED_OVER', assetCode: 'IT-000009' })])

      expect(await screen.findByText('ส่งต่อแล้ว')).toBeInTheDocument()
      expect(screen.queryByRole('button', { name: 'ส่งต่อให้คนอื่น' })).not.toBeInTheDocument()
    })
  })
})
