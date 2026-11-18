import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import { toQueryString, type QueryParams } from '../../lib/crud'
import type { Paged, ScanResultDto, StockCountDto, StockCountItemDto } from '../../types/api'

const KEY = 'stock-counts'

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
