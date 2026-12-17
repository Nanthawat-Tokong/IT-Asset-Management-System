import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { describe, expect, it } from 'vitest'
import { AuthProvider } from '../../auth/AuthProvider'
import { jsonResponse, mockFetch, newQueryClient, problem } from '../../test/helpers'
import { LoginPage } from './LoginPage'

function renderLogin(initialPath = '/login') {
  const router = createMemoryRouter(
    [
      { path: '/login', element: <LoginPage /> },
      { path: '*', element: <div>หน้าถัดไป</div> },
    ],
    { initialEntries: [initialPath] },
  )
  render(
    <QueryClientProvider client={newQueryClient()}>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </QueryClientProvider>,
  )
  return router
}

const session = {
  accessToken: 'token',
  expiresAt: '2030-01-01T00:00:00Z',
  user: { id: 'u1', username: 'staff', fullName: 'เจ้าหน้าที่', role: 'STAFF', mustChangePassword: false },
}

async function submit(username: string, password: string) {
  const user = userEvent.setup()
  await user.type(await screen.findByLabelText('ชื่อผู้ใช้'), username)
  await user.type(screen.getByLabelText('รหัสผ่าน'), password)
  await user.click(screen.getByRole('button', { name: 'เข้าสู่ระบบ' }))
}

describe('LoginPage', () => {
  it('shows the server message on 401', async () => {
    mockFetch((path) =>
      path.endsWith('/auth/refresh') ? problem(401, 'กรุณาเข้าสู่ระบบ') : problem(401, 'ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง'),
    )
    renderLogin()

    await submit('staff', 'wrong-pass')

    expect(await screen.findByText('ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง')).toBeInTheDocument()
  })

  it('shows required messages when submitting empty', async () => {
    mockFetch(() => problem(401, 'กรุณาเข้าสู่ระบบ'))
    renderLogin()

    await userEvent.setup().click(await screen.findByRole('button', { name: 'เข้าสู่ระบบ' }))

    expect(await screen.findByText('กรุณากรอกชื่อผู้ใช้')).toBeInTheDocument()
    expect(screen.getByText('กรุณากรอกรหัสผ่าน')).toBeInTheDocument()
  })

  it('lets the user see the password they typed', async () => {
    mockFetch(() => problem(401, 'กรุณาเข้าสู่ระบบ'))
    renderLogin()
    const user = userEvent.setup()
    const password = await screen.findByLabelText('รหัสผ่าน')
    await user.type(password, 'P@ssw0rd!')

    await user.click(screen.getByRole('button', { name: 'แสดงรหัสผ่าน' }))

    expect(password).toHaveAttribute('type', 'text')
    expect(password).toHaveValue('P@ssw0rd!')
  })

  it('goes to the requested page after signing in', async () => {
    mockFetch((path) => (path.endsWith('/auth/refresh') ? problem(401, 'x') : jsonResponse(session)))
    const router = renderLogin('/login?next=%2Fmaster%2Fvendors')

    await submit('staff', 'Passw0rd!')

    await waitFor(() => expect(router.state.location.pathname).toBe('/master/vendors'))
  })

  it('ignores a next address that leaves the site', async () => {
    mockFetch((path) => (path.endsWith('/auth/refresh') ? problem(401, 'x') : jsonResponse(session)))
    const router = renderLogin('/login?next=%2F%2Fevil.example')

    await submit('staff', 'Passw0rd!')

    await waitFor(() => expect(router.state.location.pathname).toBe('/dashboard'))
  })
})
