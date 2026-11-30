import { QueryClientProvider } from '@tanstack/react-query'
import { act, renderHook } from '@testing-library/react'
import type { ReactNode } from 'react'
import { describe, expect, it, vi } from 'vitest'
import { jsonResponse, mockFetch, newQueryClient, problem } from '../../test/helpers'
import type { BulkResult } from '../../types/api'
import { useBulkExecute, useBulkPreview } from './api'

const result: BulkResult = { items: [], succeeded: 0, skipped: 0 }

function setup() {
  const queryClient = newQueryClient()
  const invalidate = vi.spyOn(queryClient, 'invalidateQueries')
  const wrapper = ({ children }: { children: ReactNode }) => <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  const fetchMock = mockFetch(() => jsonResponse(result))
  return { wrapper, invalidate, fetchMock }
}

describe('bulk movement hooks', () => {
  it('preview posts the body to the preview path of the chosen action', async () => {
    const { wrapper, fetchMock, invalidate } = setup()
    const { result: hook } = renderHook(() => useBulkPreview(), { wrapper })

    let returned: BulkResult | undefined
    await act(async () => {
      returned = await hook.current.mutateAsync({ kind: 'assign', body: { assetIds: ['a1', 'a2'], holderId: 'u9', note: 'แจก' } })
    })

    expect(returned).toEqual(result)
    const [path, init] = fetchMock.mock.calls[0]
    expect(String(path)).toBe('/api/v1/assets/bulk/assign/preview')
    expect(init?.method).toBe('POST')
    expect(JSON.parse(String(init?.body))).toEqual({ assetIds: ['a1', 'a2'], holderId: 'u9', note: 'แจก' })
    expect(invalidate).not.toHaveBeenCalled()
  })

  it('execute posts to the action path and refreshes assets and movements', async () => {
    const { wrapper, fetchMock, invalidate } = setup()
    const { result: hook } = renderHook(() => useBulkExecute(), { wrapper })

    await act(async () => {
      await hook.current.mutateAsync({ kind: 'transfer', body: { assetIds: ['a1'], toLocationId: 'l2' } })
    })

    expect(String(fetchMock.mock.calls[0][0])).toBe('/api/v1/assets/bulk/transfer')
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['assets'] })
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['movements'] })
  })

  it('execute refreshes assets even when it fails, since earlier assets may already be saved', async () => {
    const { wrapper, invalidate } = setup()
    mockFetch(() => problem(500, 'เกิดข้อผิดพลาดภายในระบบ'))
    const { result: hook } = renderHook(() => useBulkExecute(), { wrapper })

    await act(async () => {
      await hook.current.mutateAsync({ kind: 'unassign', body: { assetIds: ['a1'] } }).catch(() => undefined)
    })

    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['assets'] })
    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['movements'] })
  })
})
