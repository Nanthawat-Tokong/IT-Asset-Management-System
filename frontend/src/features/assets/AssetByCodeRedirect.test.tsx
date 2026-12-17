import { screen, waitFor } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, problem, renderRoutes } from '../../test/helpers'
import type { MyAssetDetailDto } from '../../types/api'
import { AssetByCodeRedirect } from './AssetByCodeRedirect'

const routes = [
  { path: '/a/:code', element: <AssetByCodeRedirect /> },
  { path: '/assets/:id', element: <div>หน้ารายละเอียด</div> },
]

const myAsset: MyAssetDetailDto = {
  assetCode: 'IT-000001',
  govAssetNo: '7440-001-0001/68',
  categoryName: 'คอมพิวเตอร์',
  brand: 'HP',
  model: 'ProDesk 400 G9',
  serialNumber: '4CE509C1PX',
  status: 'IN_USE',
  locationName: 'ห้องไอที',
  departmentName: 'ฝ่ายไอที',
  warrantyEnd: '2028-03-31',
  serviceDeskPhone: '02-202-1133',
}

describe('AssetByCodeRedirect', () => {
  it.each(['ADMIN', 'STAFF'] as const)('sends %s to the asset detail', async (role) => {
    const fetchMock = mockFetch(() => jsonResponse({ id: 'abc' }))

    const { router } = renderRoutes(routes, '/a/IT-000001', fakeAuth(role))

    await waitFor(() => expect(router.state.location.pathname).toBe('/assets/abc'))
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/assets/by-code/IT-000001')
  })

  it('shows staff a not-found message for an unknown code', async () => {
    mockFetch(() => problem(404, 'ไม่พบข้อมูล'))

    renderRoutes(routes, '/a/IT-999999')

    expect(await screen.findByText('ไม่พบทรัพย์สินรหัส IT-999999')).toBeInTheDocument()
  })

  it('shows a general user their own asset, read only', async () => {
    const fetchMock = mockFetch((path) => jsonResponse(path.endsWith('/attachments') ? [] : myAsset))

    const { router } = renderRoutes(routes, '/a/IT-000001', fakeAuth('USER'))

    expect(await screen.findByText('4CE509C1PX')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: /IT-000001/ })).toBeInTheDocument()
    expect(screen.getByText('HP ProDesk 400 G9')).toBeInTheDocument()
    expect(screen.getByText('02-202-1133')).toBeInTheDocument()
    expect(screen.getByText('31 มี.ค. 2571')).toBeInTheDocument()
    expect(screen.queryByRole('link', { name: 'แก้ไข' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /บันทึก|แก้ไข|เปลี่ยน/ })).not.toBeInTheDocument()
    expect(screen.queryByLabelText('แนบไฟล์')).not.toBeInTheDocument()
    expect(router.state.location.pathname).toBe('/a/IT-000001')
    // Only the holder's own endpoints: the asset and its attachments, never a staff address.
    await screen.findByText('ยังไม่มีรูปหรือเอกสารของทรัพย์สินชิ้นนี้')
    expect(fetchMock.mock.calls.map(([url]) => url).sort()).toEqual([
      '/api/v1/me/assets/by-code/IT-000001',
      '/api/v1/me/assets/by-code/IT-000001/attachments',
    ])
  })

  it('gives a general user one message for anything that is not theirs', async () => {
    mockFetch(() => problem(404, 'ไม่พบข้อมูล'))

    renderRoutes(routes, '/a/IT-000002', fakeAuth('USER'))

    expect(await screen.findByText('ไม่พบทรัพย์สินนี้ในรายการของคุณ')).toBeInTheDocument()
    expect(screen.queryByText('คุณไม่มีสิทธิ์เข้าถึงหน้านี้')).not.toBeInTheDocument()
  })

  it('reports other errors to a general user', async () => {
    mockFetch(() => problem(500, 'เกิดข้อผิดพลาดภายในระบบ'))

    renderRoutes(routes, '/a/IT-000001', fakeAuth('USER'))

    expect(await screen.findByRole('alert')).toHaveTextContent('เกิดข้อผิดพลาดภายในระบบ')
  })
})
