import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, mockFetch, renderPage } from '../../test/helpers'
import { ContractsPage } from './ContractsPage'

const contract = {
  id: 'c1',
  contractNo: 'จพ.(สบส.) 038/2568',
  vendorId: 'v1',
  vendorName: 'บริษัท ทดสอบ จำกัด',
  startDate: '2025-04-01',
  endDate: '2028-03-31',
  description: null,
}
const file = { id: 'f1', fileName: 'สัญญาลงนาม.pdf', contentType: 'application/pdf', sizeBytes: 204800, createdAt: '2026-12-23T08:00:00Z' }

function mockApi() {
  return mockFetch((url) => {
    if (url.startsWith('/api/v1/contracts/c1/attachments')) return jsonResponse([file])
    if (url.startsWith('/api/v1/contracts')) return jsonResponse({ items: [contract], page: 1, pageSize: 20, total: 1 })
    if (url.startsWith('/api/v1/vendors')) return jsonResponse({ items: [{ id: 'v1', name: 'บริษัท ทดสอบ จำกัด' }], page: 1, pageSize: 200, total: 1 })
    return undefined
  })
}

describe('ContractsPage', () => {
  it('shows the files of a contract when it is opened for editing, and lets staff attach more', async () => {
    mockApi()
    const user = userEvent.setup()
    renderPage(<ContractsPage />)

    await user.click(await screen.findByRole('button', { name: 'แก้ไข' }))

    const dialog = screen.getByRole('dialog', { name: 'แก้ไขสัญญา' })
    expect(within(dialog).getByRole('heading', { name: 'ไฟล์สัญญา' })).toBeInTheDocument()
    expect(await within(dialog).findByText('สัญญาลงนาม.pdf')).toBeInTheDocument()
    expect(within(dialog).getByLabelText('แนบไฟล์')).toBeInTheDocument()
  })

  it('a new contract is saved first, then files are attached', async () => {
    mockApi()
    const user = userEvent.setup()
    renderPage(<ContractsPage />)

    await user.click(await screen.findByRole('button', { name: 'เพิ่มสัญญา' }))

    const dialog = screen.getByRole('dialog', { name: 'เพิ่มสัญญา' })
    expect(within(dialog).queryByLabelText('แนบไฟล์')).not.toBeInTheDocument()
    expect(within(dialog).getByText(/บันทึกสัญญาก่อน แล้วกด "แก้ไข" เพื่อแนบไฟล์/)).toBeInTheDocument()
  })
})
