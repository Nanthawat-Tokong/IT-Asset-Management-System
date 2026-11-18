import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import { toQueryString, type QueryParams } from '../../lib/crud'
import type {
  AssetDetailDto,
  AssetListItemDto,
  CreateAssetRequest,
  GovAssetNoProposal,
  Paged,
  ParseQrResponse,
  UpdateAssetRequest,
} from '../../types/api'

const ASSETS_KEY = 'assets'

export function useAssetList(params: QueryParams) {
  return useQuery({
    queryKey: [ASSETS_KEY, 'list', params],
    queryFn: ({ signal }) => apiFetch<Paged<AssetListItemDto>>(`/assets${toQueryString(params)}`, { signal }),
    placeholderData: keepPreviousData,
  })
}

export function useMyAssets(params: QueryParams) {
  return useQuery({
    queryKey: [ASSETS_KEY, 'mine', params],
    queryFn: ({ signal }) => apiFetch<Paged<AssetListItemDto>>(`/me/assets${toQueryString(params)}`, { signal }),
    placeholderData: keepPreviousData,
  })
}

export function useAsset(id: string | undefined) {
  return useQuery({
    queryKey: [ASSETS_KEY, 'detail', id],
    queryFn: ({ signal }) => apiFetch<AssetDetailDto>(`/assets/${id}`, { signal }),
    enabled: Boolean(id),
  })
}

export function useAssetByCode(code: string | undefined) {
  return useQuery({
    queryKey: [ASSETS_KEY, 'by-code', code],
    queryFn: ({ signal }) => apiFetch<AssetDetailDto>(`/assets/by-code/${encodeURIComponent(code ?? '')}`, { signal }),
    enabled: Boolean(code),
  })
}

export function useCreateAsset() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (body: CreateAssetRequest) => apiFetch<AssetDetailDto>('/assets', { method: 'POST', json: body }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: [ASSETS_KEY] }),
  })
}

export function useUpdateAsset() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: UpdateAssetRequest }) =>
      apiFetch<AssetDetailDto>(`/assets/${id}`, { method: 'PUT', json: body }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: [ASSETS_KEY] }),
  })
}

export function useParseQr() {
  return useMutation({
    mutationFn: (text: string) => apiFetch<ParseQrResponse>('/assets/parse-qr', { method: 'POST', json: { text } }),
  })
}

export function useNextGovAssetNo() {
  return useMutation({
    mutationFn: ({ categoryId, purchaseDate }: { categoryId: string; purchaseDate?: string }) =>
      apiFetch<GovAssetNoProposal>(`/assets/gov-asset-no/next${toQueryString({ categoryId, purchaseDate })}`),
  })
}
