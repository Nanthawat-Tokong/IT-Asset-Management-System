import { screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'
import type { Role } from '../types/api'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes } from '../test/helpers'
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

  describe('narrow sidebar on wide screens', () => {
    afterEach(() => localStorage.clear())

    it('shrinks to icons, keeps every page reachable by name, and widens again', async () => {
      const user = userEvent.setup()
      renderShell('/master/locations')

      await user.click(screen.getByRole('button', { name: 'ย่อเมนู' }))
      const widen = screen.getByRole('button', { name: 'ขยายเมนู' })
      expect(widen).toHaveAttribute('aria-pressed', 'true')
      expect(document.getElementById('app-sidebar')).toHaveAttribute('data-collapsed', 'true')
      // Icons alone: each link keeps its name for screen readers and shows it on hover.
      expect(screen.getByRole('link', { name: 'หน่วยงาน' })).toHaveAttribute('title', 'หน่วยงาน')
      expect(screen.getByRole('link', { name: 'ผู้ใช้งาน' })).toBeInTheDocument()

      await user.click(widen)
      expect(screen.getByRole('button', { name: 'ย่อเมนู' })).toHaveAttribute('aria-pressed', 'false')
      expect(document.getElementById('app-sidebar')).toHaveAttribute('data-collapsed', 'false')
    })

    it('remembers the choice for the next visit', async () => {
      const user = userEvent.setup()
      const { unmount } = renderShell()
      await user.click(screen.getByRole('button', { name: 'ย่อเมนู' }))
      unmount()

      renderShell()
      expect(screen.getByRole('button', { name: 'ขยายเมนู' })).toBeInTheDocument()
    })
  })

  it('signs out from the user menu', async () => {
    const user = userEvent.setup()
    const { auth } = renderShell()

    expect(screen.queryByRole('menuitem', { name: 'ออกจากระบบ' })).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /ผู้ทดสอบ/ }))
    await user.click(screen.getByRole('menuitem', { name: 'ออกจากระบบ' }))
    expect(auth.logout).toHaveBeenCalled()
  })

  it('the user menu shows who is signed in and leads to account settings', async () => {
    const user = userEvent.setup()
    const { router } = renderShell('/assets', 'STAFF')

    await user.click(screen.getByRole('button', { name: /ผู้ทดสอบ/ }))
    const menu = screen.getByRole('menu')
    expect(within(menu).getByText('ผู้ทดสอบ')).toBeInTheDocument()
    expect(within(menu).getByText('tester · เจ้าหน้าที่')).toBeInTheDocument()

    await user.click(within(menu).getByRole('menuitem', { name: 'ตั้งค่าบัญชี' }))
    expect(router.state.location.pathname).toBe('/account')
    expect(screen.queryByRole('menu')).not.toBeInTheDocument()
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

  describe('search in the top bar', () => {
    function renderWithAssets(found: Record<string, string>) {
      mockFetch((url) => {
        if (url.startsWith('/api/v1/notifications/unread-count')) return jsonResponse({ count: 0 })
        const code = /\/api\/v1\/assets\/by-code\/(.+)$/.exec(url)?.[1]
        if (code) return found[decodeURIComponent(code)] ? jsonResponse({ id: found[decodeURIComponent(code)] }) : problem(404, 'ไม่พบข้อมูล')
        return undefined
      })
      return renderRoutes(layoutRoutes, '/dashboard', fakeAuth('STAFF'))
    }

    it('opens the asset when the text is its code, in any letter case', async () => {
      const user = userEvent.setup()
      const { router } = renderWithAssets({ 'IT-000001': 'a1' })

      await user.type(screen.getByRole('searchbox', { name: 'ค้นหาทรัพย์สิน' }), ' it-000001 {Enter}')

      await vi.waitFor(() => expect(router.state.location.pathname).toBe('/assets/a1'))
      expect(screen.getByRole('searchbox', { name: 'ค้นหาทรัพย์สิน' })).toHaveValue('')
    })

    it('lists matching assets for any other text', async () => {
      const user = userEvent.setup()
      const { router } = renderWithAssets({})

      await user.type(screen.getByRole('searchbox', { name: 'ค้นหาทรัพย์สิน' }), 'Dell Latitude{Enter}')

      await vi.waitFor(() => expect(router.state.location.pathname).toBe('/assets'))
      expect(router.state.location.search).toBe('?q=Dell+Latitude')
    })

    it('does nothing for an empty search', async () => {
      const user = userEvent.setup()
      const { router } = renderWithAssets({})

      await user.type(screen.getByRole('searchbox', { name: 'ค้นหาทรัพย์สิน' }), '   {Enter}')

      expect(router.state.location.pathname).toBe('/dashboard')
    })

    it('is not shown to a general user, who has no asset list', () => {
      renderShell('/me', 'USER')

      expect(screen.queryByRole('searchbox')).not.toBeInTheDocument()
    })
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
