import { screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, renderRoutes } from '../../test/helpers'
import { SettingsPage } from './SettingsPage'

describe('SettingsPage', () => {
  it('loads the thresholds and saves the edited list', async () => {
    const fetchMock = mockFetch((path, init) => {
      if (path === '/api/v1/settings' && init.method === 'PUT') return jsonResponse(JSON.parse(String(init.body)))
      if (path === '/api/v1/settings') return jsonResponse({ alertThresholdsDays: [90, 30, 7] })
      return undefined
    })
    renderRoutes([{ path: '/admin/settings', element: <SettingsPage /> }], '/admin/settings', fakeAuth('ADMIN'))
    const user = userEvent.setup()

    const input = await screen.findByLabelText('แจ้งเตือนล่วงหน้า (วัน คั่นด้วยจุลภาค)')
    expect(input).toHaveValue('90, 30, 7')
    await user.clear(input)
    await user.type(input, '60, 14')
    await user.click(screen.getByRole('button', { name: 'บันทึก' }))

    await waitFor(() => {
      const put = fetchMock.mock.calls.find(([, init]) => (init as RequestInit | undefined)?.method === 'PUT')
      expect(JSON.parse(String((put![1] as RequestInit).body))).toEqual({ alertThresholdsDays: [60, 14] })
    })
  })

  it('refuses a list that is not whole numbers without calling the API', async () => {
    const fetchMock = mockFetch((path) => (path === '/api/v1/settings' ? jsonResponse({ alertThresholdsDays: [90] }) : undefined))
    renderRoutes([{ path: '/admin/settings', element: <SettingsPage /> }], '/admin/settings', fakeAuth('ADMIN'))
    const user = userEvent.setup()

    const input = await screen.findByLabelText('แจ้งเตือนล่วงหน้า (วัน คั่นด้วยจุลภาค)')
    await user.clear(input)
    await user.type(input, 'abc')
    await user.click(screen.getByRole('button', { name: 'บันทึก' }))

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(fetchMock.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'PUT')).toBe(false)
  })
})
