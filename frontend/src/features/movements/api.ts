import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import type { AssetDetailDto, BulkBody, BulkKind, BulkResult, MovementDto, Paged } from '../../types/api'

const MOVEMENTS_KEY = 'movements'

export function useMovements(assetId: string) {
  return useQuery({
    queryKey: [MOVEMENTS_KEY, assetId],
    queryFn: ({ signal }) => apiFetch<Paged<MovementDto>>(`/assets/${assetId}/movements?pageSize=100`, { signal }),
  })
}

export interface TransferBody {
  toLocationId?: string
  toDepartmentId?: string
  toHolderId?: string
  note?: string
}

type AssetAction = { action: 'assign'; body: { holderId: string; note?: string } }
  | { action: 'unassign'; body: { note?: string } }
  | { action: 'transfer'; body: TransferBody }

/** One mutation for the three actions. Everything about the asset is refetched afterwards. */
export function useAssetAction(assetId: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ action, body }: AssetAction) =>
      apiFetch<AssetDetailDto>(`/assets/${assetId}/${action}`, { method: 'POST', json: body }),
    onSuccess: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: ['assets'] }),
      queryClient.invalidateQueries({ queryKey: [MOVEMENTS_KEY, assetId] }),
    ]),
  })
}

type BulkRequest = { kind: BulkKind; body: BulkBody }

/** Checks a batch without changing anything: which assets pass and why the others would be skipped. */
export function useBulkPreview() {
  return useMutation({
    mutationFn: ({ kind, body }: BulkRequest) =>
      apiFetch<BulkResult>(`/assets/bulk/${kind}/preview`, { method: 'POST', json: body }),
  })
}

/** Runs the batch; the server judges every asset again. Lists and movement histories are refetched afterwards, even on error. */
export function useBulkExecute() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ kind, body }: BulkRequest) => apiFetch<BulkResult>(`/assets/bulk/${kind}`, { method: 'POST', json: body }),
    // Settled, not success: assets saved before a failure are already changed, so the lists must refresh either way.
    onSettled: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: ['assets'] }),
      queryClient.invalidateQueries({ queryKey: [MOVEMENTS_KEY] }),
    ]),
  })
}
