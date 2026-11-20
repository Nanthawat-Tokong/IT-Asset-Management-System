import { useEffect, useMemo, useState } from 'react'
import { toast } from 'sonner'
import { ConfirmDialog } from '../../components/ConfirmDialog'
import { Spinner } from '../../components/Spinner'
import { linkButton } from '../../components/styles'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import {
  ATTACHMENT_ACCEPT,
  attachmentsPath,
  fetchAttachment,
  formatSize,
  useAttachmentFile,
  useAttachments,
  useDeleteAttachment,
  useUploadAttachment,
  type AttachmentDto,
} from './api'

type AttachmentsPanelProps = { assetId: string; assetCode?: never; readOnly?: false } | { assetCode: string; assetId?: never; readOnly: true }

function Thumbnail({ path, attachment }: { path: string; attachment: AttachmentDto }) {
  const file = useAttachmentFile(path, attachment.id, true)
  const url = useMemo(() => (file.data ? URL.createObjectURL(file.data) : null), [file.data])
  useEffect(() => () => {
    if (url) URL.revokeObjectURL(url)
  }, [url])

  return url ? (
    <img src={url} alt={attachment.fileName} className="h-16 w-16 rounded border border-slate-200 object-cover" />
  ) : (
    <div className="h-16 w-16 rounded border border-slate-200 bg-slate-50" />
  )
}

/** Photos and documents of one asset. Staff upload and delete; the holder can only look and download. */
export function AttachmentsPanel(props: AttachmentsPanelProps) {
  const path = attachmentsPath(props)
  const attachments = useAttachments(path)
  const upload = useUploadAttachment(path)
  const remove = useDeleteAttachment(path)
  const [deleting, setDeleting] = useState<AttachmentDto | null>(null)

  async function download(attachment: AttachmentDto) {
    try {
      const blob = await fetchAttachment(path, attachment.id)
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = attachment.fileName
      link.click()
      URL.revokeObjectURL(url)
    } catch (error) {
      toast.error(errorMessage(error))
    }
  }

  async function uploadFiles(files: FileList | null) {
    for (const file of Array.from(files ?? [])) {
      try {
        await upload.mutateAsync(file)
        toast.success(`แนบ ${file.name} แล้ว`)
      } catch (error) {
        toast.error(`${file.name}: ${errorMessage(error)}`)
      }
    }
  }

  async function confirmDelete() {
    if (!deleting) return
    try {
      await remove.mutateAsync(deleting.id)
      toast.success('ลบไฟล์แล้ว')
    } catch (error) {
      toast.error(errorMessage(error))
    } finally {
      setDeleting(null)
    }
  }

  return (
    <section className="rounded-lg border border-slate-200 bg-white p-4">
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <h2 className="font-semibold">รูปภาพและเอกสาร</h2>
        {!props.readOnly && (
          <label className="text-sm text-slate-700">
            <span className="sr-only">แนบไฟล์</span>
            <input
              type="file"
              aria-label="แนบไฟล์"
              multiple
              accept={ATTACHMENT_ACCEPT}
              disabled={upload.isPending}
              onChange={(event) => {
                void uploadFiles(event.target.files)
                event.target.value = ''
              }}
            />
          </label>
        )}
      </div>

      {attachments.isLoading && <Spinner />}
      {attachments.data?.length === 0 && <p className="text-sm text-slate-500">ยังไม่มีไฟล์แนบ</p>}
      <ul className="divide-y divide-slate-100">
        {attachments.data?.map((attachment) => (
          <li key={attachment.id} className="flex items-center gap-3 py-2">
            {attachment.contentType.startsWith('image/') ? (
              <Thumbnail path={path} attachment={attachment} />
            ) : (
              <div className="flex h-16 w-16 items-center justify-center rounded border border-slate-200 text-xs font-semibold text-red-700">
                PDF
              </div>
            )}
            <div className="min-w-0 flex-1">
              <button type="button" className={`${linkButton} break-all text-left`} onClick={() => void download(attachment)}>
                {attachment.fileName}
              </button>
              <p className="text-xs text-slate-500">
                {formatSize(attachment.sizeBytes)} · {formatThaiDate(attachment.createdAt.slice(0, 10))}
              </p>
            </div>
            {!props.readOnly && (
              <button type="button" className={`${linkButton} text-red-700`} onClick={() => setDeleting(attachment)}>
                ลบ
              </button>
            )}
          </li>
        ))}
      </ul>
      <p className="mt-2 text-xs text-slate-500">รองรับ JPG, PNG, WEBP และ PDF ไม่เกิน 10 MB ต่อไฟล์</p>

      {deleting && (
        <ConfirmDialog
          title="ลบไฟล์แนบ"
          message={`ลบ ${deleting.fileName} ออกจากทรัพย์สินนี้?`}
          confirmLabel="ยืนยันการลบ"
          busy={remove.isPending}
          onConfirm={() => void confirmDelete()}
          onCancel={() => setDeleting(null)}
        />
      )}
    </section>
  )
}
