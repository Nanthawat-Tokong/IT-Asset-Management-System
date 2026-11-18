import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import type { AssetDetailDto, DepreciationDto, DisposalMethod } from '../../types/api'

export function useDepreciation(assetId: string) {
  return useQuery({
    queryKey: ['depreciation', assetId],
    queryFn: ({ signal }) => apiFetch<DepreciationDto>(`/assets/${assetId}/depreciation`, { signal }),
  })
}

export interface DisposeBody {
  method: DisposalMethod
  reason: string
  approvalDocNo: string
  disposedAt: string
  proceeds?: number
}

export function useDispose(assetId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: DisposeBody) => apiFetch<AssetDetailDto>(`/assets/${assetId}/dispose`, { method: 'POST', json: body }),
    onSuccess: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: ['assets'] }),
      queryClient.invalidateQueries({ queryKey: ['depreciation', assetId] }),
      queryClient.invalidateQueries({ queryKey: ['movements', assetId] }),
    ]),
  })
}
