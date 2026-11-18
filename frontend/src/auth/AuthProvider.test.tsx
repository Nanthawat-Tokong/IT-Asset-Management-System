import { QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Toaster } from 'sonner'
import { describe, expect, it } from 'vitest'
import { jsonResponse, mockFetch, newQueryClient, problem } from '../test/helpers'
import { AuthProvider } from './AuthProvider'
import { useAuth } from './useAuth'

const session = {
  accessToken: 'token',
  expiresAt: '2030-01-01T00:00:00Z',
  user: { id: 'u1', username: 'staff', fullName: 'เจ้าหน้าที่', role: 'STAFF', mustChangePassword: false },
}

function SessionView() {
  const { status, logout } = useAuth()
  return (
    <>
      <p>สถานะ: {status}</p>
      <button type="button" onClick={() => void logout()}>
        ออกจากระบบ
      </button>
    </>
  )
}

function renderProvider() {
  render(
    <QueryClientProvider client={newQueryClient()}>
      <AuthProvider>
        <SessionView />
      </AuthProvider>
      <Toaster />
    </QueryClientProvider>,
  )
}

describe('AuthProvider logout', () => {
  it('ends the session when the server confirms', async () => {
    mockFetch((path) => (path === '/api/v1/auth/refresh' ? jsonResponse(session) : jsonResponse(undefined, 204)))
    renderProvider()
    await screen.findByText('สถานะ: authenticated')

    await userEvent.setup().click(screen.getByRole('button', { name: 'ออกจากระบบ' }))

    expect(await screen.findByText('สถานะ: anonymous')).toBeInTheDocument()
  })

  it('stays signed in and says so when logout fails, because the cookie is still valid', async () => {
    mockFetch((path) => (path === '/api/v1/auth/refresh' ? jsonResponse(session) : problem(500, 'เกิดข้อผิดพลาดภายในระบบ')))
    renderProvider()
    await screen.findByText('สถานะ: authenticated')

    await userEvent.setup().click(screen.getByRole('button', { name: 'ออกจากระบบ' }))

    expect(await screen.findByText('ออกจากระบบไม่สำเร็จ กรุณาลองอีกครั้ง')).toBeInTheDocument()
    expect(screen.getByText('สถานะ: authenticated')).toBeInTheDocument()
  })
})
