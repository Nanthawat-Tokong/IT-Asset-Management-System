import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, renderPage } from '../../test/helpers'
import { UsersPage } from './UsersPage'

const self = {
  id: 'u1',
  username: 'tester',
  fullName: 'ผู้ทดสอบ',
  email: null,
  role: 'ADMIN',
  departmentId: null,
  departmentName: null,
  isActive: true,
  mustChangePassword: false,
  lockedUntil: null,
  createdAt: '2026-01-01T00:00:00Z',
}
const other = { ...self, id: 'u2', username: 'somchai', fullName: 'สมชาย ใจดี', role: 'USER' }

function stubApi() {
  return mockFetch((path) =>
    path.startsWith('/api/v1/users')
      ? jsonResponse({ items: [self, other], page: 1, pageSize: 20, total: 2 })
      : jsonResponse({ items: [], page: 1, pageSize: 500, total: 0 }),
  )
}

async function openEditor(username: string) {
  const user = userEvent.setup()
  const row = (await screen.findByText(username)).closest('tr')!
  await user.click(within(row).getByRole('button', { name: 'แก้ไข' }))
  return within(screen.getByRole('dialog'))
}

describe('UsersPage', () => {
  it('lets an admin change the role of someone else', async () => {
    stubApi()
    renderPage(<UsersPage />, '/', fakeAuth('ADMIN'))

    const dialog = await openEditor('somchai')

    expect(dialog.getByLabelText('บทบาท')).toBeInTheDocument()
    expect(dialog.getByLabelText('เปิดใช้งาน')).toBeInTheDocument()
  })

  it('does not offer role or active changes on your own account', async () => {
    stubApi()
    renderPage(<UsersPage />, '/', fakeAuth('ADMIN'))

    const dialog = await openEditor('tester')

    expect(dialog.queryByLabelText('บทบาท')).not.toBeInTheDocument()
    expect(dialog.queryByLabelText('เปิดใช้งาน')).not.toBeInTheDocument()
  })
})
