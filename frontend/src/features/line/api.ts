import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'

export interface LineStatus {
  enabled: boolean
  linked: boolean
  accountId: string | null
}

export interface LineLinkCode {
  code: string
  expiresAt: string
}

const KEY = ['me', 'line']

/** Polls while a code is waiting to be sent, so the card turns to "linked" by itself. */
export function useLineStatus(waiting: boolean) {
  return useQuery({
    queryKey: KEY,
    queryFn: ({ signal }) => apiFetch<LineStatus>('/me/line', { signal }),
    refetchInterval: waiting ? 5000 : false,
  })
}

export function useNewLinkCode() {
  return useMutation({ mutationFn: () => apiFetch<LineLinkCode>('/me/line/link-code', { method: 'POST' }) })
}

export function useUnlinkLine() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: () => apiFetch<void>('/me/line', { method: 'DELETE' }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: KEY }),
  })
}

export function addFriendUrl(accountId: string): string {
  return `https://line.me/R/ti/p/${encodeURIComponent(accountId)}`
}
