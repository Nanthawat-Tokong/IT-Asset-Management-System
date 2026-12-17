import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderPage } from '../../test/helpers'
import { DepartmentsPage } from './DepartmentsPage'

const IN_USE = 'ข้อมูลนี้ถูกใช้งานอยู่ ไม่สามารถลบได้ (ให้ปิดใช้งานแทน)'
const department = { id: 'd1', code: 'IT', name: 'ฝ่ายเทคโนโลยีสารสนเทศ', isActive: true }
const page = { items: [department], page: 1, pageSize: 20, total: 1 }

describe('DepartmentsPage', () => {
  it('lists departments from the API', async () => {
    mockFetch(() => jsonResponse(page))

    renderPage(<DepartmentsPage />)

    expect(await screen.findByText('IT')).toBeInTheDocument()
    expect(screen.getByText('ฝ่ายเทคโนโลยีสารสนเทศ')).toBeInTheDocument()
  })

  it('sends the search text to the API', async () => {
    const fetchMock = mockFetch(() => jsonResponse(page))
    renderPage(<DepartmentsPage />)
    await screen.findByText('IT')

    await userEvent.setup().type(screen.getByRole('searchbox'), 'เทคโน')

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([url]) => decodeURIComponent(String(url)).includes('q=เทคโน'))).toBe(true),
    )
  })

  it('validates required fields before sending', async () => {
    const fetchMock = mockFetch(() => jsonResponse(page))
    const user = userEvent.setup()
    renderPage(<DepartmentsPage />)
    await user.click(await screen.findByRole('button', { name: 'เพิ่มหน่วยงาน' }))

    await user.click(screen.getByRole('button', { name: 'บันทึก' }))

    expect(await screen.findByText('กรุณากรอกรหัส')).toBeInTheDocument()
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'POST')).toBe(false)
  })

  it('shows server field error under the input', async () => {
    mockFetch((_path, init) =>
      init.method === 'POST' ? problem(400, 'ข้อมูลไม่ถูกต้อง', { code: ['รหัสนี้ใช้ไม่ได้'] }) : jsonResponse(page),
    )
    const user = userEvent.setup()
    renderPage(<DepartmentsPage />)
    await user.click(await screen.findByRole('button', { name: 'เพิ่มหน่วยงาน' }))
    const dialog = screen.getByRole('dialog')

    await user.type(within(dialog).getByLabelText('รหัส'), 'HR')
    await user.type(within(dialog).getByLabelText('ชื่อ'), 'ฝ่ายบุคคล')
    await user.click(within(dialog).getByRole('button', { name: 'บันทึก' }))

    expect(await within(dialog).findByText('รหัสนี้ใช้ไม่ได้')).toBeInTheDocument()
  })

  it('closes the form and reloads after saving', async () => {
    let created = false
    mockFetch((_path, init) => {
      if (init.method === 'PUT') {
        created = true
        return jsonResponse({ ...department, name: 'ชื่อใหม่' })
      }
      return jsonResponse(created ? { ...page, items: [{ ...department, name: 'ชื่อใหม่' }] } : page)
    })
    const user = userEvent.setup()
    renderPage(<DepartmentsPage />)
    await user.click(await screen.findByRole('button', { name: 'แก้ไข' }))
    const name = within(screen.getByRole('dialog')).getByLabelText('ชื่อ')
    expect(name).toHaveValue('ฝ่ายเทคโนโลยีสารสนเทศ')

    await user.clear(name)
    await user.type(name, 'ชื่อใหม่')
    await user.click(screen.getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(await screen.findByText('ชื่อใหม่')).toBeInTheDocument()
  })

  it('goes back a page after deleting the only row of the last page', async () => {
    const firstPage = Array.from({ length: 20 }, (_, i) => ({ ...department, id: `d${i}`, code: `C${i}` }))
    let deleted = false
    const fetchMock = mockFetch((path, init) => {
      if (init.method === 'DELETE') {
        deleted = true
        return jsonResponse()
      }
      if (path.includes('page=2')) {
        return jsonResponse({ items: deleted ? [] : [{ ...department, id: 'last', code: 'LAST' }], page: 2, pageSize: 20, total: deleted ? 20 : 21 })
      }
      return jsonResponse({ items: firstPage, page: 1, pageSize: 20, total: deleted ? 20 : 21 })
    })
    const user = userEvent.setup()
    renderPage(<DepartmentsPage />, '/', fakeAuth('STAFF'))
    await screen.findByText('C0')
    await user.click(screen.getByRole('button', { name: 'ถัดไป' }))
    await screen.findByText('LAST')

    await user.click(screen.getByRole('button', { name: 'ลบ' }))
    await user.click(screen.getByRole('button', { name: 'ยืนยันการลบ' }))

    expect(await screen.findByText('C0')).toBeInTheDocument()
    expect(screen.queryByText('LAST')).not.toBeInTheDocument()
    const lastList = fetchMock.mock.calls.filter(([, init]) => !init?.method || init.method === 'GET').at(-1)
    expect(String(lastList?.[0])).toContain('page=1')
  })

  it('shows conflict toast when delete is refused', async () => {
    mockFetch((_path, init) => (init.method === 'DELETE' ? problem(409, IN_USE) : jsonResponse(page)))
    const user = userEvent.setup()
    renderPage(<DepartmentsPage />, '/', fakeAuth('STAFF'))

    await user.click(await screen.findByRole('button', { name: 'ลบ' }))
    await user.click(screen.getByRole('button', { name: 'ยืนยันการลบ' }))

    expect(await screen.findByText(IN_USE)).toBeInTheDocument()
  })
})
