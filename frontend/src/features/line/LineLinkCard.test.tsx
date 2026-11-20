import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, renderRoutes } from '../../test/helpers'
import { LineLinkCard } from './LineLinkCard'

function render(status: { enabled: boolean; linked: boolean; accountId: string | null }) {
  let current = status
  const fetchMock = mockFetch((path, init) => {
    if (path === '/api/v1/me/line' && init.method === 'DELETE') {
      current = { ...current, linked: false }
      return jsonResponse(undefined, 204)
    }
    if (path === '/api/v1/me/line') return jsonResponse(current)
    if (path === '/api/v1/me/line/link-code') return jsonResponse({ code: 'ABCD-EF23', expiresAt: '2026-11-20T03:10:00Z' })
    return undefined
  })
  renderRoutes([{ path: '/', element: <LineLinkCard /> }], '/', fakeAuth('USER'))
  return fetchMock
}

describe('LineLinkCard', () => {
  it('shows nothing when LINE is not turned on', async () => {
    const fetchMock = render({ enabled: false, linked: false, accountId: null })

    await waitFor(() => expect(fetchMock).toHaveBeenCalled())
    expect(screen.queryByText(/LINE/)).not.toBeInTheDocument()
  })

  it('gives a one-time code to send to the official account', async () => {
    render({ enabled: true, linked: false, accountId: '@itasset' })
    const user = userEvent.setup()

    expect(await screen.findByRole('link', { name: /@itasset/ })).toHaveAttribute('href', 'https://line.me/R/ti/p/%40itasset')
    await user.click(screen.getByRole('button', { name: 'ขอรหัสเชื่อมบัญชี' }))

    expect(await screen.findByText('ABCD-EF23')).toBeInTheDocument()
  })

  it('lets a linked person stop the LINE alerts', async () => {
    const fetchMock = render({ enabled: true, linked: true, accountId: '@itasset' })
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'ยกเลิกการเชื่อม' }))

    await waitFor(() => expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'DELETE')).toBe(true))
    expect(await screen.findByRole('button', { name: 'ขอรหัสเชื่อมบัญชี' })).toBeInTheDocument()
  })
})
