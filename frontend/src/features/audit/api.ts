import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import { toQueryString, type QueryParams } from '../../lib/crud'
import type { AuditLogDto, Paged } from '../../types/api'

export function useAuditLogs(params: QueryParams, enabled = true) {
  return useQuery({
    queryKey: ['audit-logs', params],
    queryFn: ({ signal }) => apiFetch<Paged<AuditLogDto>>(`/audit-logs${toQueryString(params)}`, { signal }),
    placeholderData: keepPreviousData,
    enabled,
  })
}
