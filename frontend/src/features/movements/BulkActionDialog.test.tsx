import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes, type FetchHandler } from '../../test/helpers'
import type { BulkResult } from '../../types/api'
import { AssetsListPage } from '../assets/AssetsListPage'

const row = (id: string, code: string, status: string) => ({
  id, assetCode: code, govAssetNo: null, categoryName: 'คอมพิวเตอร์', brand: 'HP', model: 'ProDesk', serialNumber: null,
  status, locationName: 'ห้องไอที', departmentName: null, holderName: null, warrantyEnd: null,
})

const rows = [row('a1', 'IT-000001', 'SPARE'), row('a2', 'IT-000002', 'SPARE'), row('a3', 'IT-000003', 'REPAIR')]

const preview: BulkResult = {
  succeeded: 2,
  skipped: 1,
  items: [
    { assetId: 'a1', assetCode: 'IT-000001', description: 'HP ProDesk', ok: true, reason: null,
      from: { location: 'ห้องไอที', department: null, holder: null, status: 'SPARE' },
      to: { location: 'ห้องประชุม', department: null, holder: null, status: 'SPARE' } },
    { assetId: 'a2', assetCode: 'IT-000002', description: 'HP ProDesk', ok: true, reason: null,
      from: { location: 'ห้องไอที', department: null, holder: null, status: 'SPARE' },
      to: { location: 'ห้องประชุม', department: null, holder: null, status: 'SPARE' } },
    { assetId: 'a3', assetCode: 'IT-000003', description: 'HP ProDesk', ok: false, reason: 'อยู่ระหว่างซ่อม โอนย้ายไม่ได้',
      from: { location: 'ห้องไอที', department: null, holder: null, status: 'REPAIR' }, to: null },
  ],
}

const executed: BulkResult = { ...preview, items: [preview.items[0], { ...preview.items[1], ok: false, reason: 'ข้อมูลถูกแก้ไขโดยผู้อื่น กรุณาโหลดใหม่', to: null }, preview.items[2]], succeeded: 1, skipped: 2 }

const places = {
  items: [
    { id: 'l1', code: 'L1', name: 'ห้องไอที', isActive: true },
    { id: 'l2', code: 'L2', name: 'ห้องประชุม', isActive: true },
    { id: 'l9', code: 'L9', name: 'ห้องปิดแล้ว', isActive: false },
  ],
  page: 1, pageSize: 500, total: 3,
}

function setup(extra?: FetchHandler, role: 'STAFF' | 'USER' = 'STAFF') {
  const fetchMock = mockFetch((path, init) => {
    const special = extra?.(path, init)
    if (special) return special
    if (path.startsWith('/api/v1/assets/bulk/transfer/preview')) return jsonResponse(preview)
    if (path.startsWith('/api/v1/assets/bulk/transfer')) return jsonResponse(executed)
    if (path.startsWith('/api/v1/assets')) return jsonResponse({ items: rows, page: 1, pageSize: 20, total: 3 })
    if (path.startsWith('/api/v1/locations') || path.startsWith('/api/v1/departments')) return jsonResponse(places)
    return jsonResponse({ items: [], page: 1, pageSize: 500, total: 0 })
  })
  renderRoutes([{ path: '/assets', element: <AssetsListPage /> }], '/assets', fakeAuth(role))
  return fetchMock
}

const posts = (fetchMock: ReturnType<typeof setup>, path: string) =>
  fetchMock.mock.calls.filter(([url, init]) => String(url) === path && init?.method === 'POST')

async function selectAll(user: ReturnType<typeof userEvent.setup>) {
  for (const code of ['IT-000001', 'IT-000002', 'IT-000003']) {
    await user.click(await screen.findByRole('checkbox', { name: `เลือก ${code}` }))
  }
}

async function openTransferSummary(user: ReturnType<typeof userEvent.setup>) {
  await selectAll(user)
  await user.click(screen.getByRole('button', { name: 'โอนย้าย (3)' }))
  const dialog = await screen.findByRole('dialog', { name: 'โอนย้ายหลายรายการ' })
  await user.selectOptions(within(dialog).getByLabelText('สถานที่ปลายทาง'), 'l2')
  await user.click(within(dialog).getByRole('button', { name: 'ตรวจสอบรายการ' }))
  await within(dialog).findByText('เลือก 3 รายการ · ผ่าน 2 · ไม่ผ่าน 1')
  return dialog
}

describe('bulk actions on the asset list', () => {
  it('buttons are disabled until something is selected and show the count', async () => {
    setup()
    const user = userEvent.setup()
    await screen.findByText('IT-000001')

    expect(screen.getByRole('button', { name: 'โอนย้าย (0)' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'มอบหมาย (0)' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'รับคืน (0)' })).toBeDisabled()

    await selectAll(user)
    expect(screen.getByRole('button', { name: 'โอนย้าย (3)' })).toBeEnabled()
    await user.click(screen.getByRole('button', { name: 'ล้างที่เลือก' }))
    expect(screen.getByRole('button', { name: 'โอนย้าย (0)' })).toBeDisabled()
  })

  it('plain users do not see bulk buttons', async () => {
    setup(undefined, 'USER')
    await screen.findByText('IT-000001')

    expect(screen.queryByRole('button', { name: /^โอนย้าย/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^มอบหมาย/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /^รับคืน/ })).not.toBeInTheDocument()
  })

  it('transfer needs a place or department before checking', async () => {
    setup()
    const user = userEvent.setup()
    await selectAll(user)
    await user.click(screen.getByRole('button', { name: 'โอนย้าย (3)' }))
    const dialog = await screen.findByRole('dialog', { name: 'โอนย้ายหลายรายการ' })

    expect(within(dialog).getByRole('button', { name: 'ตรวจสอบรายการ' })).toBeDisabled()
    await user.selectOptions(within(dialog).getByLabelText('สถานที่ปลายทาง'), 'l2')
    expect(within(dialog).getByRole('button', { name: 'ตรวจสอบรายการ' })).toBeEnabled()
  })

  it('only active places and departments are offered', async () => {
    setup()
    const user = userEvent.setup()
    await selectAll(user)
    await user.click(screen.getByRole('button', { name: 'โอนย้าย (3)' }))
    const dialog = await screen.findByRole('dialog', { name: 'โอนย้ายหลายรายการ' })
    const select = within(dialog).getByLabelText('สถานที่ปลายทาง')

    await waitFor(() => expect(within(select).getByRole('option', { name: 'ห้องประชุม' })).toBeInTheDocument())
    expect(within(select).queryByRole('option', { name: 'ห้องปิดแล้ว' })).not.toBeInTheDocument()
  })

  it('summary shows counts, from → to for passing items and reasons for skipped ones', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()

    const dialog = await openTransferSummary(user)

    const body = JSON.parse(String(posts(fetchMock, '/api/v1/assets/bulk/transfer/preview')[0][1]?.body))
    expect(body).toEqual({ assetIds: ['a1', 'a2', 'a3'], toLocationId: 'l2' })
    const passing = within(dialog).getByRole('table', { name: 'รายการที่จะดำเนินการ' })
    expect(within(passing).getAllByRole('row')).toHaveLength(3)
    expect(within(passing).getAllByText('ห้องไอที → ห้องประชุม')).toHaveLength(2)
    const skipped = within(dialog).getByRole('table', { name: 'รายการที่ข้าม' })
    expect(within(skipped).getByText('IT-000003')).toBeInTheDocument()
    expect(within(skipped).getByText('อยู่ระหว่างซ่อม โอนย้ายไม่ได้')).toBeInTheDocument()
    expect(within(dialog).getByRole('button', { name: 'ยืนยันดำเนินการ 2 รายการ' })).toBeEnabled()
  })

  it('confirm is disabled when nothing passes', async () => {
    const nothing: BulkResult = { succeeded: 0, skipped: 3, items: preview.items.map((i) => ({ ...i, ok: false, reason: 'มีผู้ถืออยู่แล้ว', to: null })) }
    setup((path) => (path.startsWith('/api/v1/assets/bulk/transfer/preview') ? jsonResponse(nothing) : undefined))
    const user = userEvent.setup()
    await selectAll(user)
    await user.click(screen.getByRole('button', { name: 'โอนย้าย (3)' }))
    const dialog = await screen.findByRole('dialog', { name: 'โอนย้ายหลายรายการ' })
    await user.selectOptions(within(dialog).getByLabelText('สถานที่ปลายทาง'), 'l2')
    await user.click(within(dialog).getByRole('button', { name: 'ตรวจสอบรายการ' }))

    expect(await within(dialog).findByRole('button', { name: 'ยืนยันดำเนินการ 0 รายการ' })).toBeDisabled()
  })

  it('back returns to the form without executing', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    const dialog = await openTransferSummary(user)

    await user.click(within(dialog).getByRole('button', { name: 'ย้อนกลับ' }))

    expect(within(dialog).getByLabelText('สถานที่ปลายทาง')).toHaveValue('l2')
    expect(posts(fetchMock, '/api/v1/assets/bulk/transfer')).toHaveLength(0)
  })

  it('confirm executes once, shows the result and keeps only skipped assets selected', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    const dialog = await openTransferSummary(user)

    await user.click(within(dialog).getByRole('button', { name: 'ยืนยันดำเนินการ 2 รายการ' }))

    expect(await within(dialog).findByText('สำเร็จ 1 รายการ · ข้าม 2 รายการ')).toBeInTheDocument()
    expect(within(dialog).getByText('ข้อมูลถูกแก้ไขโดยผู้อื่น กรุณาโหลดใหม่')).toBeInTheDocument()
    expect(posts(fetchMock, '/api/v1/assets/bulk/transfer')).toHaveLength(1)
    await user.click(within(dialog).getByRole('button', { name: 'เสร็จสิ้น' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(screen.getByRole('checkbox', { name: 'เลือก IT-000001' })).not.toBeChecked()
    expect(screen.getByRole('checkbox', { name: 'เลือก IT-000002' })).toBeChecked()
    expect(screen.getByRole('button', { name: 'โอนย้าย (2)' })).toBeEnabled()
  })

  it('confirm acts only on the assets that passed the summary', async () => {
    const fetchMock = setup()
    const user = userEvent.setup()
    const dialog = await openTransferSummary(user)

    await user.click(within(dialog).getByRole('button', { name: 'ยืนยันดำเนินการ 2 รายการ' }))
    await within(dialog).findByText('สำเร็จ 1 รายการ · ข้าม 2 รายการ')

    const body = JSON.parse(String(posts(fetchMock, '/api/v1/assets/bulk/transfer')[0][1]?.body))
    expect(body).toEqual({ assetIds: ['a1', 'a2'], toLocationId: 'l2' })
  })

  it('API errors stay in the dialog', async () => {
    setup((path) => (path.startsWith('/api/v1/assets/bulk/transfer/preview')
      ? problem(400, 'ข้อมูลไม่ถูกต้อง', { toLocationId: ['ไม่พบข้อมูลที่เลือกหรือถูกปิดใช้งาน'] })
      : undefined))
    const user = userEvent.setup()
    await selectAll(user)
    await user.click(screen.getByRole('button', { name: 'โอนย้าย (3)' }))
    const dialog = await screen.findByRole('dialog', { name: 'โอนย้ายหลายรายการ' })
    await user.selectOptions(within(dialog).getByLabelText('สถานที่ปลายทาง'), 'l2')
    await user.click(within(dialog).getByRole('button', { name: 'ตรวจสอบรายการ' }))

    expect(await within(dialog).findByRole('alert')).toHaveTextContent('ไม่พบข้อมูลที่เลือกหรือถูกปิดใช้งาน')
    expect(screen.getByRole('dialog', { name: 'โอนย้ายหลายรายการ' })).toBeInTheDocument()
  })

  it('confirm is sent once even when clicked twice', async () => {
    let release: (() => void) | undefined
    const fetchMock = setup()
    fetchMock.mockImplementation(async (input: RequestInfo | URL) => {
      const path = String(input)
      if (path === '/api/v1/assets/bulk/transfer') {
        await new Promise<void>((resolve) => { release = resolve })
        return jsonResponse(executed)
      }
      if (path.startsWith('/api/v1/assets/bulk/transfer/preview')) return jsonResponse(preview)
      if (path.startsWith('/api/v1/assets')) return jsonResponse({ items: rows, page: 1, pageSize: 20, total: 3 })
      return jsonResponse(places)
    })
    const user = userEvent.setup()
    const dialog = await openTransferSummary(user)
    const confirm = within(dialog).getByRole('button', { name: 'ยืนยันดำเนินการ 2 รายการ' })

    await user.click(confirm)
    await user.click(confirm)
    release?.()

    await within(dialog).findByText('สำเร็จ 1 รายการ · ข้าม 2 รายการ')
    expect(fetchMock.mock.calls.filter(([url, init]) => String(url) === '/api/v1/assets/bulk/transfer' && init?.method === 'POST')).toHaveLength(1)
  })

  it('cannot be closed while the batch runs, so the result is not lost', async () => {
    let release: (r: Response) => void = () => {}
    setup((path, init) =>
      path === '/api/v1/assets/bulk/transfer' && init.method === 'POST'
        ? new Promise<Response>((resolve) => { release = resolve })
        : undefined)
    const user = userEvent.setup()
    const dialog = await openTransferSummary(user)

    await user.click(within(dialog).getByRole('button', { name: 'ยืนยันดำเนินการ 2 รายการ' }))
    const close = within(dialog).getByRole('button', { name: 'ปิด' })
    expect(close).toBeDisabled()
    await user.keyboard('{Escape}')
    expect(screen.getByRole('dialog', { name: 'โอนย้ายหลายรายการ' })).toBeInTheDocument()

    release(jsonResponse(executed))
    expect(await screen.findByText('สำเร็จ 1 รายการ · ข้าม 2 รายการ')).toBeInTheDocument()
    expect(within(screen.getByRole('dialog')).getByRole('button', { name: 'ปิด' })).toBeEnabled()
  })

  it('assign sends the chosen holder', async () => {
    const fetchMock = setup((path) => {
      if (path.startsWith('/api/v1/users/lookup')) return jsonResponse([{ id: 'u9', username: 'somchai', fullName: 'สมชาย ใจดี', departmentName: null }])
      if (path.startsWith('/api/v1/assets/bulk/assign/preview')) return jsonResponse({ ...preview, items: preview.items.slice(0, 1), succeeded: 1, skipped: 0 })
      return undefined
    })
    const user = userEvent.setup()
    await user.click(await screen.findByRole('checkbox', { name: 'เลือก IT-000001' }))
    await user.click(screen.getByRole('button', { name: 'มอบหมาย (1)' }))
    const dialog = await screen.findByRole('dialog', { name: 'มอบหมายหลายรายการ' })
    expect(within(dialog).getByRole('button', { name: 'ตรวจสอบรายการ' })).toBeDisabled()
    await user.type(within(dialog).getByPlaceholderText('พิมพ์ชื่อหรือชื่อผู้ใช้'), 'สม')
    await user.click(await within(dialog).findByRole('button', { name: /สมชาย ใจดี/ }))
    await user.click(within(dialog).getByRole('button', { name: 'ตรวจสอบรายการ' }))

    await within(dialog).findByText('เลือก 1 รายการ · ผ่าน 1 · ไม่ผ่าน 0')
    const body = JSON.parse(String(posts(fetchMock, '/api/v1/assets/bulk/assign/preview')[0][1]?.body))
    expect(body).toEqual({ assetIds: ['a1'], holderId: 'u9' })
  })
})
