import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes, type FetchHandler } from '../../test/helpers'
import type { LoanRequestDto } from '../../types/api'
import { LoanQueuePage } from './LoanQueuePage'

const loan: LoanRequestDto = {
  id: 'r1', requesterName: 'สมหญิง ใจดี', categoryId: 'c1', categoryName: 'โน้ตบุ๊ก', assetCode: null, purpose: 'อบรม',
  startDate: '2026-12-01', dueDate: '2026-12-05', status: 'PENDING', decisionNote: null, decidedAt: null, returnedAt: null,
  createdAt: '2026-11-18T00:00:00Z', handoverToName: null,
}

function render(items: LoanRequestDto[], extra?: FetchHandler) {
  const fetchMock = mockFetch((path, init) => {
    const special = extra?.(path, init)
    if (special) return special
    if (path.startsWith('/api/v1/assets')) {
      return jsonResponse({ items: [{ id: 'a9', assetCode: 'IT-000009', brand: 'Dell', model: 'Latitude' }], page: 1, pageSize: 100, total: 1 })
    }
    return jsonResponse({ items, page: 1, pageSize: 20, total: items.length })
  })
  renderRoutes([{ path: '/loans', element: <LoanQueuePage /> }], '/loans', fakeAuth('STAFF'))
  return fetchMock
}

describe('LoanQueuePage', () => {
  it('links the lent machine to its asset page by code, and shows a dash before one is chosen', async () => {
    render([loan, { ...loan, id: 'r2', requesterName: 'สมปอง ดีใจ', status: 'APPROVED', assetCode: 'IT-000009' }])

    expect(await screen.findByRole('link', { name: 'IT-000009' })).toHaveAttribute('href', '/a/IT-000009')
    const pendingRow = screen.getByText('สมหญิง ใจดี').closest('tr')!
    expect(within(pendingRow).queryByRole('link')).not.toBeInTheDocument()
    expect(within(pendingRow).getByText('-')).toBeInTheDocument()
  })

  it('lists pending requests by default', async () => {
    const fetchMock = render([loan])

    expect(await screen.findByText('สมหญิง ใจดี')).toBeInTheDocument()
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes('status=PENDING'))).toBe(true)
  })

  it('approves with a spare machine of the requested category', async () => {
    const fetchMock = render([loan], (path, init) =>
      path === '/api/v1/loan-requests/r1/approve' && init.method === 'POST' ? jsonResponse({ ...loan, status: 'APPROVED' }) : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'อนุมัติ' }))
    const dialog = await screen.findByRole('dialog')
    await user.selectOptions(await within(dialog).findByLabelText(/เครื่องที่ให้ยืม/), 'a9')
    await user.click(within(dialog).getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => {
      const call = fetchMock.mock.calls.find(([url]) => String(url).endsWith('/r1/approve'))!
      expect(JSON.parse(String(call[1]?.body))).toMatchObject({ assetId: 'a9' })
    })
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes('categoryId=c1') && String(url).includes('status=SPARE'))).toBe(true)
  })

  it('needs a reason to reject and shows a refusal from the server', async () => {
    render([loan], (path, init) =>
      path === '/api/v1/loan-requests/r1/reject' && init.method === 'POST' ? problem(409, 'สถานะของรายการนี้ไม่อนุญาตให้ทำรายการนี้') : undefined,
    )
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'ปฏิเสธ' }))
    const dialog = await screen.findByRole('dialog')
    expect(within(dialog).getByRole('button', { name: 'บันทึก' })).toBeDisabled()
    await user.type(within(dialog).getByLabelText(/เหตุผล/), 'ไม่มีเครื่อง')
    await user.click(within(dialog).getByRole('button', { name: 'บันทึก' }))

    expect(await screen.findByText('สถานะของรายการนี้ไม่อนุญาตให้ทำรายการนี้')).toBeInTheDocument()
  })

  it('records a return for an approved loan only', async () => {
    const fetchMock = render([{ ...loan, status: 'APPROVED', assetCode: 'IT-000009' }], (path, init) =>
      path === '/api/v1/loan-requests/r1/return' && init.method === 'POST' ? jsonResponse({ ...loan, status: 'RETURNED' }) : undefined,
    )
    const user = userEvent.setup()

    expect(screen.queryByRole('button', { name: 'อนุมัติ' })).not.toBeInTheDocument()
    await user.click(await screen.findByRole('button', { name: 'รับคืน' }))
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'รับคืน' }))

    await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => String(url).endsWith('/r1/return'))).toBe(true))
  })
})
