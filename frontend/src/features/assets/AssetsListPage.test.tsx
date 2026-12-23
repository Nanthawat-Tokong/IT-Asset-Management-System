import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'
import { jsonResponse, mockFetch, renderRoutes } from '../../test/helpers'
import { AssetsListPage } from './AssetsListPage'

const asset = {
  id: 'a1',
  assetCode: 'IT-000001',
  govAssetNo: '7440-001-0001/68',
  categoryName: 'เครื่องคอมพิวเตอร์ตั้งโต๊ะ',
  brand: 'HP',
  model: 'ProDesk 400 G9',
  serialNumber: '4CE509C1PX',
  status: 'IN_USE',
  locationName: 'ห้องปฏิบัติงานไอที',
  departmentName: null,
  holderName: 'สมชาย ผู้ใช้งาน',
  warrantyEnd: '2028-03-31',
}

const routes = [
  { path: '/assets', element: <AssetsListPage /> },
  { path: '/assets/new', element: <div>ฟอร์มใหม่</div> },
  { path: '/assets/:id', element: <div>หน้ารายละเอียด</div> },
]

function stubApi() {
  return mockFetch((path) =>
    path.startsWith('/api/v1/assets')
      ? jsonResponse({ items: [asset], page: 1, pageSize: 20, total: 1 })
      : jsonResponse({ items: [], page: 1, pageSize: 500, total: 0 }),
  )
}

function assetRequests(fetchMock: ReturnType<typeof stubApi>) {
  return fetchMock.mock.calls.map(([url]) => decodeURIComponent(String(url))).filter((url) => url.startsWith('/api/v1/assets'))
}

describe('AssetsListPage', () => {
  it('sends filters from the URL to the API', async () => {
    const fetchMock = stubApi()

    renderRoutes(routes, '/assets?status=SPARE&q=hp&page=2')
    await screen.findByText('IT-000001')

    const url = assetRequests(fetchMock)[0]
    expect(url).toContain('status=SPARE')
    expect(url).toContain('q=hp')
    expect(url).toContain('page=2')
  })

  it('limits the search box to what the API accepts', async () => {
    stubApi()

    renderRoutes(routes, '/assets')
    await screen.findByText('IT-000001')

    expect(screen.getByRole('searchbox')).toHaveAttribute('maxlength', '200')
  })

  it('shows the row with Thai dates and status', async () => {
    stubApi()

    renderRoutes(routes, '/assets')

    const row = (await screen.findByText('31 มี.ค. 2571')).closest('tr')!
    expect(within(row).getByText('ใช้งาน')).toBeInTheDocument()
  })

  it('navigates to detail on row click', async () => {
    stubApi()
    const { router } = renderRoutes(routes, '/assets')

    await userEvent.setup().click(await screen.findByText('IT-000001'))

    await waitFor(() => expect(router.state.location.pathname).toBe('/assets/a1'))
  })

  it('puts a changed filter in the URL and returns to page 1', async () => {
    stubApi()
    const { router } = renderRoutes(routes, '/assets?page=3')
    await screen.findByText('IT-000001')

    await userEvent.setup().selectOptions(screen.getByLabelText('สถานะ'), 'REPAIR')

    await waitFor(() => expect(router.state.location.search).toBe('?status=REPAIR'))
  })

  it('puts debounced search text in the URL', async () => {
    const fetchMock = stubApi()
    const { router } = renderRoutes(routes, '/assets')
    await screen.findByText('IT-000001')

    await userEvent.setup().type(screen.getByRole('searchbox'), '4ce')

    await waitFor(() => expect(router.state.location.search).toBe('?q=4ce'))
    await waitFor(() => expect(assetRequests(fetchMock).some((url) => url.includes('q=4ce'))).toBe(true))
    expect(assetRequests(fetchMock).some((url) => url.includes('q=4&') || url.endsWith('q=4'))).toBe(false)
  })

  it('opens the new asset form', async () => {
    stubApi()
    const { router } = renderRoutes(routes, '/assets')

    await userEvent.setup().click(await screen.findByRole('link', { name: 'เพิ่มทรัพย์สิน' }))

    await waitFor(() => expect(router.state.location.pathname).toBe('/assets/new'))
  })

  it('prints QR labels for the selected rows without opening the asset', async () => {
    const fetchMock = mockFetch((path) =>
      path.startsWith('/api/v1/reports/qr-labels')
        ? new Response(new Blob(['%PDF']), { status: 200 })
        : path.startsWith('/api/v1/assets')
          ? jsonResponse({ items: [asset], page: 1, pageSize: 20, total: 1 })
          : jsonResponse({ items: [], page: 1, pageSize: 500, total: 0 }),
    )
    URL.createObjectURL = () => 'blob:x'
    URL.revokeObjectURL = () => {}
    const user = userEvent.setup()

    renderRoutes(routes, '/assets')
    await screen.findByText('IT-000001')
    expect(screen.getByRole('button', { name: /พิมพ์ฉลาก QR/ })).toBeDisabled()

    await user.click(screen.getByRole('checkbox', { name: 'เลือก IT-000001' }))
    expect(screen.queryByText('หน้ารายละเอียด')).not.toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'พิมพ์ฉลาก QR (1)' }))

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([url]) => String(url).startsWith('/api/v1/reports/qr-labels?format=pdf&assetIds=a1'))).toBe(true),
    )
  })

  it('prints roll labels for a label printer, one label per page', async () => {
    const fetchMock = mockFetch((path) =>
      path.startsWith('/api/v1/reports/qr-label-roll')
        ? new Response(new Blob(['%PDF']), { status: 200 })
        : path.startsWith('/api/v1/assets')
          ? jsonResponse({ items: [asset], page: 1, pageSize: 20, total: 1 })
          : jsonResponse({ items: [], page: 1, pageSize: 500, total: 0 }),
    )
    URL.createObjectURL = () => 'blob:x'
    URL.revokeObjectURL = () => {}
    const user = userEvent.setup()

    renderRoutes(routes, '/assets')
    await screen.findByText('IT-000001')
    expect(screen.getByRole('button', { name: /ฉลากม้วน/ })).toBeDisabled()
    await user.click(screen.getByRole('checkbox', { name: 'เลือก IT-000001' }))
    await user.click(screen.getByRole('button', { name: 'ฉลากม้วน 50×30 มม. (1)' }))

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([url]) => String(url).startsWith('/api/v1/reports/qr-label-roll?format=pdf&assetIds=a1'))).toBe(true),
    )
  })
})
