import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useCallback, useEffect, useRef, useState } from 'react'
import { useAuth } from '../../auth/useAuth'
import { ApiError, apiFetch } from '../../lib/api'
import { toQueryString, type QueryParams } from '../../lib/crud'
import type { Paged, ScanResultDto, StockCountDto, StockCountItemDto } from '../../types/api'
import { enqueueScan, readQueue, removeQueuedScan, scansOf, type QueuedScan } from './offlineQueue'

const KEY = 'stock-counts'
/** Answers that say "not now" rather than "this scan is wrong": 401 signed out, 408 timeout, 429 too many requests. */
const RETRY_LATER = new Set([401, 408, 429])

export function useStockCounts(params: QueryParams) {
  return useQuery({
    queryKey: [KEY, 'list', params],
    queryFn: ({ signal }) => apiFetch<Paged<StockCountDto>>(`/stock-counts${toQueryString(params)}`, { signal }),
  })
}

export function useStockCount(id: string) {
  return useQuery({
    queryKey: [KEY, 'detail', id],
    queryFn: ({ signal }) => apiFetch<StockCountDto>(`/stock-counts/${id}`, { signal }),
  })
}

export function useStockCountItems(id: string, params: QueryParams) {
  return useQuery({
    queryKey: [KEY, 'items', id, params],
    queryFn: ({ signal }) => apiFetch<Paged<StockCountItemDto>>(`/stock-counts/${id}/items${toQueryString(params)}`, { signal }),
    placeholderData: keepPreviousData,
  })
}

export function useOpenStockCount() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (name: string) => apiFetch<StockCountDto>('/stock-counts', { method: 'POST', json: { name } }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: [KEY] }),
  })
}

export function useCloseStockCount(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => apiFetch<StockCountDto>(`/stock-counts/${id}/close`, { method: 'POST' }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: [KEY] }),
  })
}

export function useScan(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: { text: string; locationId: string }) =>
      apiFetch<ScanResultDto>(`/stock-counts/${id}/scans`, { method: 'POST', json: body }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: [KEY] }),
  })
}

/**
 * Sends the scans waiting in the phone's queue, oldest first: on start, when the phone comes back online, and every
 * 15 seconds while any are waiting. A scan the server refuses (for example, the round was closed meanwhile) is
 * dropped and reported; a network or server failure stops the run so the rest are tried again later.
 */
export function useOfflineScans() {
  const queryClient = useQueryClient()
  const userId = useAuth().user?.id
  const [waiting, setWaiting] = useState(() => scansOf(readQueue(), userId).length)
  const [failures, setFailures] = useState<string[]>([])
  const running = useRef(false)

  const flush = useCallback(async () => {
    if (running.current || !navigator.onLine || scansOf(readQueue(), userId).length === 0) return
    running.current = true
    const left = (queue: QueuedScan[]) => scansOf(queue, userId).length
    try {
      for (const scan of scansOf(readQueue(), userId)) {
        try {
          await apiFetch<ScanResultDto>(`/stock-counts/${scan.countId}/scans`, {
            method: 'POST',
            json: { text: scan.text, locationId: scan.locationId, scannedAt: scan.scannedAt },
          })
          setWaiting(left(removeQueuedScan(scan.id)))
        } catch (error) {
          // Keep the scan and try later when the problem is not the scan itself: no connection, a server fault,
          // a timeout, too many requests, or a session that ran out while offline (sent again after signing in).
          if (!(error instanceof ApiError) || error.status >= 500 || RETRY_LATER.has(error.status)) break
          setWaiting(left(removeQueuedScan(scan.id)))
          setFailures((current) => [...current, error.message])
        }
      }
    } finally {
      running.current = false
      void queryClient.invalidateQueries({ queryKey: [KEY] })
    }
  }, [queryClient, userId])

  useEffect(() => {
    const onOnline = () => void flush()
    window.addEventListener('online', onOnline)
    const timer = setInterval(onOnline, 15_000)
    onOnline()
    return () => {
      window.removeEventListener('online', onOnline)
      clearInterval(timer)
    }
  }, [flush])

  const keep = useCallback(
    (scan: Omit<QueuedScan, 'id' | 'userId'>) => setWaiting(scansOf(enqueueScan({ ...scan, userId }), userId).length),
    [userId],
  )
  const clearFailures = useCallback(() => setFailures([]), [])

  return { waiting, failures, keep, flush, clearFailures }
}
