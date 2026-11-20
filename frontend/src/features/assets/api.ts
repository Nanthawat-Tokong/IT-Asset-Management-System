import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'
import { toQueryString, type QueryParams } from '../../lib/crud'
import type {
  AssetDetailDto,
  AssetListItemDto,
  CreateAssetRequest,
  GovAssetNoProposal,
  MyAssetDetailDto,
  Paged,
  ParseQrResponse,
  RevealedLicenseKey,
  UpdateAssetRequest,
} from '../../types/api'

const ASSETS_KEY = 'assets'

export function useInvalidateAssets() {
  const queryClient = useQueryClient()
  return () => queryClient.invalidateQueries({ queryKey: [ASSETS_KEY] })
}

/** Not a query, so the key is never kept in the query cache. */
export function revealLicenseKey(id: string) {
  return apiFetch<RevealedLicenseKey>(`/assets/${id}/license-key/reveal`, { method: 'POST' })
}

/** Sets a new key, or removes the key when it is null. */
export function saveLicenseKey(id: string, licenseKey: string | null, rowVersion: number) {
  return apiFetch<AssetDetailDto>(`/assets/${id}/license-key`, { method: 'PUT', json: { licenseKey, rowVersion } })
}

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

export function useMyAssetByCode(code: string | undefined) {
  return useQuery({
    queryKey: [ASSETS_KEY, 'mine', 'by-code', code],
    queryFn: ({ signal }) => apiFetch<MyAssetDetailDto>(`/me/assets/by-code/${encodeURIComponent(code ?? '')}`, { signal }),
    enabled: Boolean(code),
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
    // The scanned text may hold a license key, so it is not kept after the request.
    gcTime: 0,
    mutationFn: (text: string) => apiFetch<ParseQrResponse>('/assets/parse-qr', { method: 'POST', json: { text } }),
  })
}

export function useNextGovAssetNo() {
  return useMutation({
    mutationFn: ({ categoryId, purchaseDate }: { categoryId: string; purchaseDate?: string }) =>
      apiFetch<GovAssetNoProposal>(`/assets/gov-asset-no/next${toQueryString({ categoryId, purchaseDate })}`),
  })
}

export interface AssetImportRow {
  row: number
  assetCode: string | null
  /** Keyed by the column header of the file. */
  errors: Record<string, string[]>
}

export interface AssetImportResult {
  dryRun: boolean
  total: number
  imported: number
  rows: AssetImportRow[]
}

/** Checks (dryRun) or imports an Excel file. Nothing is saved unless every row is valid. */
export function useImportAssets() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ file, dryRun }: { file: File; dryRun: boolean }) => {
      const form = new FormData()
      form.append('file', file)
      return apiFetch<AssetImportResult>(`/assets/import?dryRun=${dryRun}`, { method: 'POST', form })
    },
    onSuccess: (result) => {
      if (result.imported > 0) void queryClient.invalidateQueries({ queryKey: [ASSETS_KEY] })
    },
  })
}

export function fetchImportTemplate(): Promise<Blob> {
  return apiFetch<Blob>('/assets/import/template', { blob: true })
}
