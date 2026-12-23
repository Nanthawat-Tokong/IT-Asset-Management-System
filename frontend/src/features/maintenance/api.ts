import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import { toQueryString, type QueryParams } from '../../lib/crud'
import type { AssigneeDto, MaintenanceDto, Paged } from '../../types/api'

const KEY = 'maintenance'

export function useMaintenanceQueue(params: QueryParams) {
  return useQuery({
    queryKey: [KEY, params],
    queryFn: ({ signal }) => apiFetch<Paged<MaintenanceDto>>(`/maintenance${toQueryString(params)}`, { signal }),
  })
}

export type MaintenanceAction =
  | { action: 'start'; body: Record<string, never> }
  | { action: 'send-to-vendor'; body: { vendorTicketNo: string } }
  | { action: 'resolve'; body: { resolution: string; cost?: number } }
  | { action: 'cancel'; body: { note?: string } }
  | { action: 'assign'; body: { assigneeId: string } }

export function useMaintenanceAction(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ action, body }: MaintenanceAction) =>
      apiFetch<MaintenanceDto>(`/maintenance/${id}/${action}`, { method: 'POST', json: body }),
    onSuccess: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: [KEY] }),
      queryClient.invalidateQueries({ queryKey: ['assets'] }),
    ]),
  })
}

/** Active IT staff, by name: who a repair can be given to. */
export function useAssignees() {
  return useQuery({
    queryKey: [KEY, 'assignees'],
    queryFn: ({ signal }) => apiFetch<AssigneeDto[]>('/maintenance/assignees', { signal }),
  })
}

export function useAssetMaintenance(assetId: string) {
  return useQuery({
    queryKey: [KEY, 'asset', assetId],
    queryFn: ({ signal }) => apiFetch<Paged<MaintenanceDto>>(`/assets/${assetId}/maintenance?pageSize=100`, { signal }),
  })
}

export type AssetMaintenanceAction =
  | { path: 'maintenance'; body: { assetId: string; symptom: string } }
  | { path: 'maintenance/preventive'; body: { assetId: string; performedOn: string; note?: string; cost?: number } }

export function useAssetMaintenanceAction() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ path, body }: AssetMaintenanceAction) => apiFetch<MaintenanceDto>(`/${path}`, { method: 'POST', json: body }),
    onSuccess: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: [KEY] }),
      queryClient.invalidateQueries({ queryKey: ['assets'] }),
    ]),
  })
}
