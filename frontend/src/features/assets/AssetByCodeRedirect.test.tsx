import { screen, waitFor } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes } from '../../test/helpers'
import { AssetByCodeRedirect } from './AssetByCodeRedirect'

const routes = [
  { path: '/a/:code', element: <AssetByCodeRedirect /> },
  { path: '/assets/:id', element: <div>หน้ารายละเอียด</div> },
]

describe('AssetByCodeRedirect', () => {
  it('redirects to the asset detail', async () => {
    const fetchMock = mockFetch(() => jsonResponse({ id: 'abc' }))

    const { router } = renderRoutes(routes, '/a/IT-000001')

    await waitFor(() => expect(router.state.location.pathname).toBe('/assets/abc'))
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/assets/by-code/IT-000001')
  })

  it('shows not-found message for unknown code', async () => {
    mockFetch(() => problem(404, 'ไม่พบข้อมูล'))

    renderRoutes(routes, '/a/IT-999999')

    expect(await screen.findByText('ไม่พบทรัพย์สินรหัส IT-999999')).toBeInTheDocument()
  })

  it('shows the forbidden page to a user without access', async () => {
    mockFetch(() => problem(403, 'คุณไม่มีสิทธิ์ดำเนินการนี้'))

    renderRoutes(routes, '/a/IT-000001', fakeAuth('USER'))

    expect(await screen.findByText('คุณไม่มีสิทธิ์เข้าถึงหน้านี้')).toBeInTheDocument()
  })
})
