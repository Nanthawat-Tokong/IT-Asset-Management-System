import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { jsonResponse, mockFetch, renderPage } from '../../test/helpers'
import { ResetPasswordDialog } from './ResetPasswordDialog'

const target = { id: 'u9', username: 'somchai', fullName: 'สมชาย ใจดี' }

describe('ResetPasswordDialog', () => {
  it('requires at least 8 characters', async () => {
    const fetchMock = mockFetch(() => jsonResponse(undefined, 204))
    const user = userEvent.setup()
    renderPage(<ResetPasswordDialog user={target} onClose={vi.fn()} />)

    await user.type(screen.getByLabelText('รหัสผ่านใหม่'), '1234567')
    await user.click(screen.getByRole('button', { name: 'รีเซ็ตรหัสผ่าน' }))

    expect(await screen.findByText('รหัสผ่านต้องมีอย่างน้อย 8 ตัวอักษร')).toBeInTheDocument()
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('sends the new password and closes', async () => {
    const fetchMock = mockFetch(() => jsonResponse(undefined, 204))
    const onClose = vi.fn()
    const user = userEvent.setup()
    renderPage(<ResetPasswordDialog user={target} onClose={onClose} />)

    await user.type(screen.getByLabelText('รหัสผ่านใหม่'), 'Start-Pass1')
    await user.click(screen.getByRole('button', { name: 'รีเซ็ตรหัสผ่าน' }))

    await waitFor(() => expect(onClose).toHaveBeenCalled())
    const [url, init] = fetchMock.mock.calls[0]
    expect(url).toBe('/api/v1/users/u9/reset-password')
    expect(init?.body).toBe('{"newPassword":"Start-Pass1"}')
  })
})
