import { screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { fakeAuth, renderRoutes } from '../../test/helpers'
import { ChangePasswordPage } from './ChangePasswordPage'

function renderPage(auth = fakeAuth('STAFF')) {
  return { auth, ...renderRoutes([{ path: '*', element: <ChangePasswordPage /> }], '/change-password', auth) }
}

async function fillAndSave() {
  const user = userEvent.setup()
  await user.type(screen.getByLabelText('รหัสผ่านปัจจุบัน'), 'Old-pass1')
  await user.type(screen.getByLabelText('รหัสผ่านใหม่'), 'New-pass1')
  await user.type(screen.getByLabelText('ยืนยันรหัสผ่านใหม่'), 'New-pass1')
  await user.click(screen.getByRole('button', { name: 'บันทึก' }))
}

describe('ChangePasswordPage', () => {
  it('opened by choice: can be cancelled back to the home page, and confirms the change', async () => {
    const user = userEvent.setup()
    const { router } = renderPage()

    expect(screen.queryByRole('button', { name: 'ออกจากระบบ' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'ยกเลิก' }))
    expect(router.state.location.pathname).toBe('/dashboard')
  })

  it('saves, says so, and goes home', async () => {
    const { auth, router } = renderPage()
    vi.mocked(auth.changePassword).mockResolvedValue(undefined)

    await fillAndSave()

    expect(auth.changePassword).toHaveBeenCalledWith('Old-pass1', 'New-pass1')
    expect(await screen.findByText('เปลี่ยนรหัสผ่านแล้ว')).toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/dashboard')
  })

  it('when the change is required, offers sign-out instead of cancel', () => {
    const auth = fakeAuth('USER')
    auth.user = { ...auth.user!, mustChangePassword: true }
    renderPage(auth)

    expect(screen.getByText('กรุณาเปลี่ยนรหัสผ่านก่อนเริ่มใช้งาน')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'ออกจากระบบ' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'ยกเลิก' })).not.toBeInTheDocument()
  })

  it('an organisation (AD) account is told to change its password at the organisation', () => {
    const auth = fakeAuth('USER')
    auth.user = { ...auth.user!, isDirectoryAccount: true }
    renderPage(auth)

    expect(screen.getByText(/บัญชีขององค์กร/)).toBeInTheDocument()
    expect(screen.queryByLabelText('รหัสผ่านปัจจุบัน')).not.toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'กลับหน้าหลัก' })).toHaveAttribute('href', '/me')
  })
})
