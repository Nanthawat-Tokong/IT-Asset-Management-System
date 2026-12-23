import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import type { HandoverCandidateDto, LoanHandoverOfferDto, LoanRequestDto, Paged } from '../../types/api'

export interface MyMaintenanceDto {
  id: string
  assetCode: string
  assetName: string
  symptom: string
  status: 'OPEN' | 'IN_PROGRESS' | 'SENT_TO_VENDOR' | 'RESOLVED' | 'CANCELLED'
  resolution: string | null
  reportedAt: string
  resolvedAt: string | null
}

export function useMyRequests() {
  return useQuery({
    queryKey: ['loan-requests', 'mine'],
    queryFn: ({ signal }) => apiFetch<Paged<LoanRequestDto>>('/me/requests?pageSize=50', { signal }),
  })
}

export function useMyMaintenance() {
  return useQuery({
    queryKey: ['maintenance', 'mine'],
    queryFn: ({ signal }) => apiFetch<Paged<MyMaintenanceDto>>('/me/maintenance?pageSize=50', { signal }),
  })
}

export interface CreateLoanBody {
  categoryId: string
  purpose: string
  startDate: string
  dueDate: string
}

export function useCreateLoan() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateLoanBody) => apiFetch<LoanRequestDto>('/loan-requests', { method: 'POST', json: body }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['loan-requests'] }),
  })
}

export function useCancelLoan() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => apiFetch<LoanRequestDto>(`/loan-requests/${id}/cancel`, { method: 'POST' }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['loan-requests'] }),
  })
}

/** People the borrower can hand a borrowed asset on to, found by name. */
export function useHandoverCandidates(q: string, enabled: boolean) {
  return useQuery({
    queryKey: ['handover-candidates', q],
    queryFn: ({ signal }) =>
      apiFetch<HandoverCandidateDto[]>(`/loan-requests/handover-candidates?q=${encodeURIComponent(q)}`, { signal }),
    enabled,
  })
}

/** Assets someone else is offering the caller. */
export function useIncomingHandovers() {
  return useQuery({
    queryKey: ['loan-requests', 'handovers', 'incoming'],
    queryFn: ({ signal }) => apiFetch<LoanHandoverOfferDto[]>('/loan-requests/handovers/incoming', { signal }),
  })
}

export function useOfferHandover() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ loanId, ...body }: { loanId: string; toUserId: string; note: string | null }) =>
      apiFetch<LoanRequestDto>(`/loan-requests/${loanId}/handover`, { method: 'POST', json: body }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['loan-requests'] }),
  })
}

/** cancel: the borrower takes the offer back; accept / decline: the person offered it answers. */
export function useAnswerHandover() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ loanId, action }: { loanId: string; action: 'cancel' | 'accept' | 'decline' }) =>
      apiFetch<LoanRequestDto>(`/loan-requests/${loanId}/handover/${action}`, { method: 'POST' }),
    // Accepting also changes the caller's assets: refresh everything on the page.
    onSuccess: () => queryClient.invalidateQueries(),
  })
}

export function useReportMyRepair() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: { assetId: string; symptom: string }) => apiFetch<unknown>('/maintenance', { method: 'POST', json: body }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['maintenance'] }),
  })
}
