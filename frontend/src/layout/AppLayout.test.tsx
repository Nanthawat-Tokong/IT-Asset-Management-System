import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import type { Role } from '../types/api'
import { fakeAuth, jsonResponse, mockFetch, renderRoutes } from '../test/helpers'
import { AppLayout } from './AppLayout'

const layoutRoutes = [{ path: '/', element: <AppLayout />, children: [{ path: '*', element: <p>เนื้อหา</p> }] }]

function renderShell(path = '/assets', role: Role = 'ADMIN', unread = 0, auth = fakeAuth(role)) {
  mockFetch((url) => (url.startsWith('/api/v1/notifications/unread-count') ? jsonResponse({ count: unread }) : undefined))
  return { auth, ...renderRoutes(layoutRoutes, path, auth) }
}

const menuButton = () => screen.getByRole('button', { name: 'เปิดเมนู' })

describe('AppLayout', () => {
  it('opens the drawer from ☰ and closes it after choosing a page', async () => {
    const user = userEvent.setup()
    renderShell('/dashboard')

    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
    await user.click(menuButton())
    expect(menuButton()).toHaveAttribute('aria-expanded', 'true')
    await user.click(screen.getByRole('link', { name: 'ทรัพย์สิน' }))
    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
  })

  it('closes the drawer on Escape and on the backdrop', async () => {
    const user = userEvent.setup()
    renderShell()

    await user.click(menuButton())
    await user.keyboard('{Escape}')
    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')

    await user.click(menuButton())
    await user.click(screen.getByTestId('menu-backdrop'))
    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByTestId('menu-backdrop')).not.toBeInTheDocument()
  })

  it('collapses and expands a menu group', async () => {
    const user = userEvent.setup()
    renderShell('/master/locations')

    const group = screen.getByRole('button', { name: 'ข้อมูลหลัก' })
    expect(group).toHaveAttribute('aria-expanded', 'true')
    await user.click(group)
    expect(screen.queryByRole('link', { name: 'หน่วยงาน' })).not.toBeInTheDocument()
    await user.click(group)
    expect(screen.getByRole('link', { name: 'หน่วยงาน' })).toBeInTheDocument()
  })

  it('signs out from the user menu', async () => {
    const user = userEvent.setup()
    const { auth } = renderShell()

    expect(screen.queryByRole('menuitem', { name: 'ออกจากระบบ' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /ผู้ทดสอบ/ }))
    await user.click(screen.getByRole('menuitem', { name: 'ออกจากระบบ' }))
    expect(auth.logout).toHaveBeenCalled()
  })

  it('the user menu shows who is signed in and leads to the change-password page', async () => {
    const user = userEvent.setup()
    const { router } = renderShell('/assets', 'STAFF')

    await user.click(screen.getByRole('button', { name: /ผู้ทดสอบ/ }))
    const menu = screen.getByRole('menu')
    expect(within(menu).getByText('ผู้ทดสอบ')).toBeInTheDocument()
    expect(within(menu).getByText('tester · เจ้าหน้าที่')).toBeInTheDocument()

    await user.click(within(menu).getByRole('menuitem', { name: 'เปลี่ยนรหัสผ่าน' }))
    expect(router.state.location.pathname).toBe('/change-password')
    expect(screen.queryByRole('menu')).not.toBeInTheDocument()
  })

  it('an organisation (AD) account has no change-password item: its password is changed at the organisation', async () => {
    const user = userEvent.setup()
    const auth = fakeAuth('USER')
    auth.user = { ...auth.user!, isDirectoryAccount: true }
    renderShell('/me', 'USER', 0, auth)

    await user.click(screen.getByRole('button', { name: /ผู้ทดสอบ/ }))
    expect(screen.queryByRole('menuitem', { name: 'เปลี่ยนรหัสผ่าน' })).not.toBeInTheDocument()
    expect(screen.getByRole('menuitem', { name: 'ออกจากระบบ' })).toBeInTheDocument()
  })

  it('closes the user menu on Escape', async () => {
    const user = userEvent.setup()
    renderShell()

    await user.click(screen.getByRole('button', { name: /ผู้ทดสอบ/ }))
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('menuitem', { name: 'ออกจากระบบ' })).not.toBeInTheDocument()
  })

  it('shows no badge for 0 unread', async () => {
    renderShell('/assets', 'ADMIN', 0)

    const link = await screen.findByRole('link', { name: 'การแจ้งเตือน (ยังไม่อ่าน 0)' })
    expect(link).toHaveTextContent(/^$/)
  })

  it('shows 99+ for 120 unread', async () => {
    renderShell('/assets', 'ADMIN', 120)

    const link = await screen.findByRole('link', { name: 'การแจ้งเตือน (ยังไม่อ่าน 120)' })
    expect(link).toHaveTextContent('99+')
  })

  it('a USER sees only ทรัพย์สินของฉัน', () => {
    renderShell('/me', 'USER')

    const nav = screen.getByRole('navigation', { name: 'เมนูหลัก' })
    expect(within(nav).getAllByRole('link')).toHaveLength(1)
    expect(within(nav).getByRole('link', { name: 'ทรัพย์สินของฉัน' })).toBeInTheDocument()
    expect(within(nav).queryAllByRole('button')).toHaveLength(0)
  })

  it('a long full name is truncated', () => {
    const auth = fakeAuth('STAFF')
    auth.user = { ...auth.user!, fullName: 'นายทดสอบ นามสกุลยาวมากเป็นพิเศษสำหรับตรวจการตัดคำ' }
    renderShell('/assets', 'STAFF', 0, auth)

    expect(screen.getByText(auth.user.fullName)).toHaveClass('truncate')
  })

  it.each([
    ['ADMIN', '/dashboard'],
    ['USER', '/me'],
  ] as const)('the app name in the sidebar takes a %s home to %s and closes the drawer', async (role, home) => {
    const user = userEvent.setup()
    renderShell('/notifications', role)

    await user.click(menuButton())
    const link = screen.getByRole('link', { name: 'ระบบจัดการครุภัณฑ์ไอที' })
    expect(link).toHaveAttribute('href', home)
    await user.click(link)
    expect(menuButton()).toHaveAttribute('aria-expanded', 'false')
  })

  it('switches between light and dark from the top bar', async () => {
    const user = userEvent.setup()
    renderShell()

    const html = document.documentElement
    const wasDark = html.classList.contains('dark')
    const button = screen.getByRole('button', { name: wasDark ? 'เปลี่ยนเป็นโหมดสว่าง' : 'เปลี่ยนเป็นโหมดมืด' })
    await user.click(button)
    expect(html.classList.contains('dark')).toBe(!wasDark)
    expect(button).toHaveAccessibleName(wasDark ? 'เปลี่ยนเป็นโหมดมืด' : 'เปลี่ยนเป็นโหมดสว่าง')
    await user.click(button)
    expect(html.classList.contains('dark')).toBe(wasDark)
  })

  it('keeps the page content and the copyright line', () => {
    renderShell()

    expect(screen.getByText('เนื้อหา')).toBeInTheDocument()
    expect(screen.getByRole('contentinfo')).toHaveTextContent('Nanthawat Tokong')
  })
})
