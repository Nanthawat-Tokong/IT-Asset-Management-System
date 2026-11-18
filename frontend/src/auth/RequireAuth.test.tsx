import { screen, waitFor } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fakeAuth, renderRoutes } from '../test/helpers'
import { RequireAuth } from './RequireAuth'
import { RequireRole } from './RequireRole'

const routes = [
  {
    element: <RequireAuth />,
    children: [
      { path: '/change-password', element: <div>เปลี่ยนรหัส</div> },
      { path: '/assets', element: <div>ทรัพย์สิน</div> },
      {
        element: <RequireRole roles={['ADMIN']} />,
        children: [{ path: '/admin/users', element: <div>ผู้ใช้งาน</div> }],
      },
    ],
  },
  { path: '/login', element: <div>เข้าสู่ระบบ</div> },
]

describe('RequireAuth', () => {
  it('redirects a user who must change password to /change-password', async () => {
    const auth = fakeAuth('STAFF')
    auth.user!.mustChangePassword = true

    const { router } = renderRoutes(routes, '/assets', auth)

    await waitFor(() => expect(router.state.location.pathname).toBe('/change-password'))
    expect(screen.getByText('เปลี่ยนรหัส')).toBeInTheDocument()
  })

  it('sends anonymous visitors to login and remembers the page', async () => {
    const { router } = renderRoutes(routes, '/assets?status=SPARE', fakeAuth('STAFF', { status: 'anonymous', user: null }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/login'))
    expect(new URLSearchParams(router.state.location.search).get('next')).toBe('/assets?status=SPARE')
  })

  it('shows nothing of the page while the session is loading', () => {
    renderRoutes(routes, '/assets', fakeAuth('STAFF', { status: 'loading', user: null }))

    expect(screen.queryByText('ทรัพย์สิน')).not.toBeInTheDocument()
    expect(screen.getByRole('status')).toBeInTheDocument()
  })
})

describe('RequireRole', () => {
  it('shows the forbidden page to other roles', () => {
    renderRoutes(routes, '/admin/users', fakeAuth('STAFF'))

    expect(screen.getByText('คุณไม่มีสิทธิ์เข้าถึงหน้านี้')).toBeInTheDocument()
    expect(screen.queryByText('ผู้ใช้งาน')).not.toBeInTheDocument()
  })

  it('shows the page to an allowed role', () => {
    renderRoutes(routes, '/admin/users', fakeAuth('ADMIN'))

    expect(screen.getByText('ผู้ใช้งาน')).toBeInTheDocument()
  })
})
