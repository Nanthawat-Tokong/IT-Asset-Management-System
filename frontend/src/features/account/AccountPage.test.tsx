import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { resetThemeForTests, THEME_KEY } from '../../lib/theme'
import { fakeAuth, jsonResponse, mockFetch, problem, renderPage } from '../../test/helpers'
import type { AccountDto } from '../../types/api'
import { AccountPage } from './AccountPage'

const account: AccountDto = {
  username: 'somying',
  fullName: 'สมหญิง ใจดี',
  role: 'STAFF',
  departmentName: 'ฝ่ายเทคโนโลยีสารสนเทศ',
  email: 'somying@example.org',
  isDirectoryAccount: false,
}

function render(overrides: Partial<AccountDto> = {}, auth = fakeAuth('STAFF')) {
  mockFetch((url) => (url.startsWith('/api/v1/auth/account') ? jsonResponse({ ...account, ...overrides }) : undefined))
  return { auth, ...renderPage(<AccountPage />, '/account', auth) }
}

afterEach(() => {
  localStorage.clear()
  resetThemeForTests()
  document.documentElement.classList.remove('dark')
})

describe('AccountPage', () => {
  it('shows the account read-only, with where to get it changed', async () => {
    render()

    const info = await screen.findByRole('region', { name: 'ข้อมูลบัญชี' })
    expect(within(info).getByText('สมหญิง ใจดี')).toBeInTheDocument()
    expect(within(info).getByText('somying')).toBeInTheDocument()
    expect(within(info).getByText('เจ้าหน้าที่')).toBeInTheDocument()
    expect(within(info).getByText('ฝ่ายเทคโนโลยีสารสนเทศ')).toBeInTheDocument()
    expect(within(info).getByText('somying@example.org')).toBeInTheDocument()
    expect(within(info).getByText(/ติดต่อผู้ดูแลระบบ/)).toBeInTheDocument()
    expect(within(info).queryByRole('textbox')).not.toBeInTheDocument()
  })

  it('shows a dash for a missing department or e-mail', async () => {
    render({ departmentName: null, email: null })

    const info = await screen.findByRole('region', { name: 'ข้อมูลบัญชี' })
    expect(within(info).getAllByText('-')).toHaveLength(2)
  })

  it('changes the password, says so, and clears the form', async () => {
    const user = userEvent.setup()
    const { auth } = render()
    vi.mocked(auth.changePassword).mockResolvedValue(undefined)
    const box = await screen.findByRole('region', { name: 'เปลี่ยนรหัสผ่าน' })

    await user.type(within(box).getByLabelText('รหัสผ่านปัจจุบัน'), 'Old-pass1')
    await user.type(within(box).getByLabelText('รหัสผ่านใหม่'), 'New-pass1')
    await user.type(within(box).getByLabelText('ยืนยันรหัสผ่านใหม่'), 'New-pass1')
    await user.click(within(box).getByRole('button', { name: 'บันทึก' }))

    expect(auth.changePassword).toHaveBeenCalledWith('Old-pass1', 'New-pass1')
    expect(await screen.findByText('เปลี่ยนรหัสผ่านแล้ว')).toBeInTheDocument()
    await waitFor(() => expect(within(box).getByLabelText('รหัสผ่านปัจจุบัน')).toHaveValue(''))
  })

  it('shows the server\'s answer for a wrong current password', async () => {
    const user = userEvent.setup()
    const { auth } = render()
    const { ApiError } = await import('../../lib/api')
    vi.mocked(auth.changePassword).mockRejectedValue(
      new ApiError({ status: 400, title: 'ข้อมูลไม่ถูกต้อง', errors: { currentPassword: ['รหัสผ่านปัจจุบันไม่ถูกต้อง'] } }),
    )
    const box = await screen.findByRole('region', { name: 'เปลี่ยนรหัสผ่าน' })

    await user.type(within(box).getByLabelText('รหัสผ่านปัจจุบัน'), 'Wrong-pass1')
    await user.type(within(box).getByLabelText('รหัสผ่านใหม่'), 'New-pass1')
    await user.type(within(box).getByLabelText('ยืนยันรหัสผ่านใหม่'), 'New-pass1')
    await user.click(within(box).getByRole('button', { name: 'บันทึก' }))

    expect(await within(box).findByText('รหัสผ่านปัจจุบันไม่ถูกต้อง')).toBeInTheDocument()
  })

  it('an organisation (AD) account is sent to the organisation for its password', async () => {
    const auth = fakeAuth('USER')
    auth.user = { ...auth.user!, isDirectoryAccount: true }
    render({ isDirectoryAccount: true }, auth)

    const box = await screen.findByRole('region', { name: 'เปลี่ยนรหัสผ่าน' })
    expect(within(box).getByText(/บัญชีขององค์กร/)).toBeInTheDocument()
    expect(within(box).queryByLabelText('รหัสผ่านปัจจุบัน')).not.toBeInTheDocument()
  })

  it('chooses light, dark or follow the computer', async () => {
    const user = userEvent.setup()
    render()
    const box = await screen.findByRole('region', { name: 'การแสดงผล' })

    expect(within(box).getByRole('radio', { name: 'ตามการตั้งค่าของเครื่อง' })).toBeChecked()
    await user.click(within(box).getByRole('radio', { name: 'มืด' }))
    expect(document.documentElement).toHaveClass('dark')
    expect(localStorage.getItem(THEME_KEY)).toBe('dark')
    await user.click(within(box).getByRole('radio', { name: 'สว่าง' }))
    expect(document.documentElement).not.toHaveClass('dark')
  })

  it('says so when the account cannot be loaded', async () => {
    mockFetch(() => problem(500, 'ระบบขัดข้อง'))
    renderPage(<AccountPage />, '/account')

    expect(await screen.findByRole('alert')).toBeInTheDocument()
  })
})
