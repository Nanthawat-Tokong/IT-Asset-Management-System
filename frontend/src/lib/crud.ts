import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import type { Paged } from '../types/api'
import { apiFetch } from './api'

export type QueryParams = Record<string, string | number | boolean | undefined>

/** "?a=1&b=2", leaving out empty values. */
export function toQueryString(params: QueryParams): string {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== '') search.set(key, String(value))
  }
  const text = search.toString()
  return text ? `?${text}` : ''
}

export function createCrudHooks<TItem extends { id: string }, TCreate, TUpdate = TCreate>(resource: string) {
  const path = `/${resource}`

  function useInvalidate() {
    const queryClient = useQueryClient()
    return () => queryClient.invalidateQueries({ queryKey: [resource] })
  }

  return {
    useList(params: QueryParams) {
      return useQuery({
        queryKey: [resource, params],
        queryFn: ({ signal }) => apiFetch<Paged<TItem>>(`${path}${toQueryString(params)}`, { signal }),
        placeholderData: keepPreviousData,
      })
    },
    useCreate() {
      const invalidate = useInvalidate()
      return useMutation({
        mutationFn: (body: TCreate) => apiFetch<TItem>(path, { method: 'POST', json: body }),
        onSuccess: invalidate,
      })
    },
    useUpdate() {
      const invalidate = useInvalidate()
      return useMutation({
        mutationFn: ({ id, body }: { id: string; body: TUpdate }) =>
          apiFetch<TItem>(`${path}/${id}`, { method: 'PUT', json: body }),
        onSuccess: invalidate,
      })
    },
    useRemove() {
      const invalidate = useInvalidate()
      return useMutation({
        mutationFn: (id: string) => apiFetch<void>(`${path}/${id}`, { method: 'DELETE' }),
        onSuccess: invalidate,
      })
    },
  }
}
