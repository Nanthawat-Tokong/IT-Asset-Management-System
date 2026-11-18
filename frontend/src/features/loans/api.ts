import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import { toQueryString, type QueryParams } from '../../lib/crud'
import type { LoanRequestDto, Paged } from '../../types/api'

const LOANS_KEY = 'loan-requests'

export function useLoanQueue(params: QueryParams) {
  return useQuery({
    queryKey: [LOANS_KEY, params],
    queryFn: ({ signal }) => apiFetch<Paged<LoanRequestDto>>(`/loan-requests${toQueryString(params)}`, { signal }),
  })
}

export type LoanAction =
  | { action: 'approve'; body: { assetId: string; note?: string } }
  | { action: 'reject'; body: { note: string } }
  | { action: 'return'; body: { note?: string } }

export function useLoanAction(id: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ action, body }: LoanAction) =>
      apiFetch<LoanRequestDto>(`/loan-requests/${id}/${action}`, { method: 'POST', json: body }),
    onSuccess: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: [LOANS_KEY] }),
      queryClient.invalidateQueries({ queryKey: ['assets'] }),
    ]),
  })
}
