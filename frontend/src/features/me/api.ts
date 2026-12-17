import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import type { LoanRequestDto, Paged } from '../../types/api'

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

export function useReportMyRepair() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: { assetId: string; symptom: string }) => apiFetch<unknown>('/maintenance', { method: 'POST', json: body }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['maintenance'] }),
  })
}
