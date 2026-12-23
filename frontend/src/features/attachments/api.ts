import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { apiFetch } from '../../lib/api'

export interface AttachmentDto {
  id: string
  fileName: string
  contentType: string
  sizeBytes: number
  createdAt: string
}

export function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`
}

export const ATTACHMENT_ACCEPT = 'image/jpeg,image/png,image/webp,application/pdf'

/** Staff address by asset or contract id; the holder's own view by asset code, like their asset page. */
export function attachmentsPath(target: { assetId?: string; assetCode?: string; contractId?: string }): string {
  if (target.contractId) return `/contracts/${target.contractId}/attachments`
  return target.assetId
    ? `/assets/${target.assetId}/attachments`
    : `/me/assets/by-code/${encodeURIComponent(target.assetCode ?? '')}/attachments`
}

export function useAttachments(path: string) {
  return useQuery({
    queryKey: ['attachments', path],
    queryFn: ({ signal }) => apiFetch<AttachmentDto[]>(path, { signal }),
  })
}

export function useAttachmentFile(path: string, attachmentId: string, enabled: boolean) {
  return useQuery({
    queryKey: ['attachment-file', path, attachmentId],
    queryFn: ({ signal }) => apiFetch<Blob>(`${path}/${attachmentId}`, { signal, blob: true }),
    enabled,
    staleTime: Infinity,
  })
}

export function fetchAttachment(path: string, attachmentId: string): Promise<Blob> {
  return apiFetch<Blob>(`${path}/${attachmentId}`, { blob: true })
}

export function useUploadAttachment(path: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (file: File) => {
      const form = new FormData()
      form.append('file', file)
      return apiFetch<AttachmentDto>(path, { method: 'POST', form })
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['attachments', path] }),
  })
}

export function useDeleteAttachment(path: string) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (attachmentId: string) => apiFetch<void>(`${path}/${attachmentId}`, { method: 'DELETE' }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['attachments', path] }),
  })
}
