import { screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fakeAuth, jsonResponse, mockFetch, renderRoutes } from '../../test/helpers'
import { AttachmentsPanel } from './AttachmentsPanel'

const photo = { id: 'p1', fileName: 'front.png', contentType: 'image/png', sizeBytes: 2048, createdAt: '2026-11-20T03:00:00Z' }
const manual = { id: 'd1', fileName: 'manual.pdf', contentType: 'application/pdf', sizeBytes: 1_572_864, createdAt: '2026-11-19T03:00:00Z' }

beforeEach(() => {
  vi.stubGlobal('URL', Object.assign(URL, { createObjectURL: vi.fn(() => 'blob:x'), revokeObjectURL: vi.fn() }))
  vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
})
afterEach(() => vi.restoreAllMocks())

describe('AttachmentsPanel for staff', () => {
  function render(list: unknown[]) {
    let items = list
    const fetchMock = mockFetch((path, init) => {
      const base = '/api/v1/assets/a1/attachments'
      if (path === base && init.method === 'POST') {
        items = [photo, ...items]
        return jsonResponse(photo, 201)
      }
      if (path === base) return jsonResponse(items)
      if (path === `${base}/d1` && init.method === 'DELETE') {
        items = items.filter((i) => (i as { id: string }).id !== 'd1')
        return jsonResponse(undefined, 204)
      }
      if (path.startsWith(`${base}/`)) return new Response('bytes', { status: 200 })
      return undefined
    })
    renderRoutes([{ path: '/', element: <AttachmentsPanel assetId="a1" /> }], '/', fakeAuth('STAFF'))
    return fetchMock
  }

  it('lists files with their size and shows a thumbnail for images', async () => {
    render([photo, manual])

    expect(await screen.findByText('manual.pdf')).toBeInTheDocument()
    expect(screen.getByText(/1\.5 MB/)).toBeInTheDocument()
    expect(await screen.findByRole('img', { name: 'front.png' })).toHaveAttribute('src', 'blob:x')
  })

  it('uploads a chosen file as multipart and shows it in the list', async () => {
    const fetchMock = render([manual])
    const user = userEvent.setup()
    await screen.findByText('manual.pdf')

    await user.upload(screen.getByLabelText('แนบไฟล์'), new File(['x'], 'front.png', { type: 'image/png' }))

    expect(await screen.findByText('front.png')).toBeInTheDocument()
    const upload = fetchMock.mock.calls.find(([, init]) => init?.method === 'POST')!
    expect((upload[1]!.body as FormData).get('file')).toBeInstanceOf(File)
  })

  it('deletes a file only after confirming', async () => {
    const fetchMock = render([manual])
    const user = userEvent.setup()
    const row = (await screen.findByText('manual.pdf')).closest('li')!

    await user.click(within(row).getByRole('button', { name: 'ลบ' }))
    expect(fetchMock.mock.calls.some(([, init]) => init?.method === 'DELETE')).toBe(false)
    await user.click(screen.getByRole('button', { name: 'ยืนยันการลบ' }))

    await waitFor(() => expect(screen.queryByText('manual.pdf')).not.toBeInTheDocument())
  })
})

describe('AttachmentsPanel for the holder', () => {
  it('lists and downloads by asset code, with no upload or delete', async () => {
    const fetchMock = mockFetch((path) => {
      const base = '/api/v1/me/assets/by-code/IT-000001/attachments'
      if (path === base) return jsonResponse([manual])
      if (path === `${base}/d1`) return new Response('pdf', { status: 200 })
      return undefined
    })
    renderRoutes([{ path: '/', element: <AttachmentsPanel assetCode="IT-000001" readOnly /> }], '/', fakeAuth('USER'))
    const user = userEvent.setup()

    await user.click(await screen.findByRole('button', { name: 'manual.pdf' }))

    await waitFor(() =>
      expect(fetchMock.mock.calls.some(([url]) => String(url) === '/api/v1/me/assets/by-code/IT-000001/attachments/d1')).toBe(true),
    )
    expect(screen.queryByLabelText('แนบไฟล์')).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'ลบ' })).not.toBeInTheDocument()
  })
})
