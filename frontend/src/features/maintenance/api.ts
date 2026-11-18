import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import { toQueryString, type QueryParams } from '../../lib/crud'
import type { MaintenanceDto, Paged } from '../../types/api'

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
