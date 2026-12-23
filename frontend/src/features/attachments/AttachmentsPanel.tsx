import { useEffect, useRef, useState, type DragEvent } from 'react'
import { toast } from 'sonner'
import { ConfirmDialog } from '../../components/ConfirmDialog'
import { Modal } from '../../components/Modal'
import { Spinner } from '../../components/Spinner'
import { cardClass, dangerLinkButton, linkButton } from '../../components/styles'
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

type AttachmentsPanelProps =
  | { assetId: string; assetCode?: never; contractId?: never; readOnly?: false }
  | { assetCode: string; assetId?: never; contractId?: never; readOnly: true }
  | { contractId: string; assetId?: never; assetCode?: never; readOnly?: false }

const TEXT = {
  asset: {
    heading: 'รูปภาพและเอกสาร',
    hint: 'เก็บรูปเครื่อง ใบเสร็จ ใบรับประกัน หรือคู่มือของทรัพย์สินชิ้นนี้',
    none: 'ยังไม่มีรูปหรือเอกสารของทรัพย์สินชิ้นนี้',
    from: 'ทรัพย์สินนี้',
  },
  contract: {
    heading: 'ไฟล์สัญญา',
    hint: 'เก็บสัญญาที่ลงนามแล้ว ภาคผนวก หรือเอกสารแนบของสัญญานี้',
    none: 'ยังไม่มีไฟล์ของสัญญานี้',
    from: 'สัญญานี้',
  },
}

const isImage = (attachment: AttachmentDto) => attachment.contentType.startsWith('image/')

/**
 * Shows a fetched image. The object URL is made and revoked by the same effect and written straight to the element,
 * so a remount (React StrictMode, or a preview opened on an already cached file) never shows a revoked URL.
 */
function BlobImage({ blob, alt, className }: { blob: Blob; alt: string; className: string }) {
  const ref = useRef<HTMLImageElement>(null)
  useEffect(() => {
    const url = URL.createObjectURL(blob)
    if (ref.current) ref.current.src = url
    return () => URL.revokeObjectURL(url)
  }, [blob])
  return <img ref={ref} alt={alt} className={className} />
}

function Thumbnail({ path, attachment }: { path: string; attachment: AttachmentDto }) {
  const file = useAttachmentFile(path, attachment.id, true)
  return file.data ? (
    <BlobImage blob={file.data} alt={attachment.fileName} className="h-16 w-16 rounded border border-slate-200 object-cover" />
  ) : (
    <div className="h-16 w-16 rounded border border-slate-200 bg-slate-50" />
  )
}

function ImagePreview({ path, attachment, onClose }: { path: string; attachment: AttachmentDto; onClose: () => void }) {
  const file = useAttachmentFile(path, attachment.id, true)
  return (
    <Modal title={attachment.fileName} onClose={onClose} wide>
      {file.data ? (
        <BlobImage blob={file.data} alt={attachment.fileName} className="mx-auto max-h-[70vh] rounded object-contain" />
      ) : (
        <Spinner />
      )}
    </Modal>
  )
}

/** Photos and documents of one asset or contract. Staff upload and delete; an asset's holder can only look and download. */
export function AttachmentsPanel(props: AttachmentsPanelProps) {
  const path = attachmentsPath(props)
  const text = props.contractId ? TEXT.contract : TEXT.asset
  const attachments = useAttachments(path)
  const upload = useUploadAttachment(path)
  const remove = useDeleteAttachment(path)
  const [deleting, setDeleting] = useState<AttachmentDto | null>(null)
  const [previewing, setPreviewing] = useState<AttachmentDto | null>(null)
  const [dragging, setDragging] = useState(false)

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

  async function view(attachment: AttachmentDto) {
    if (isImage(attachment)) {
      setPreviewing(attachment)
      return
    }
    // The tab is opened before the file arrives, while the click still counts, so pop-up blockers let it through.
    const tab = window.open('', '_blank')
    try {
      const blob = await fetchAttachment(path, attachment.id)
      const url = URL.createObjectURL(blob)
      if (tab) tab.location.href = url
      setTimeout(() => URL.revokeObjectURL(url), 60_000)
    } catch (error) {
      tab?.close()
      toast.error(errorMessage(error))
    }
  }

  async function uploadFiles(files: FileList | File[] | null) {
    for (const file of Array.from(files ?? [])) {
      try {
        await upload.mutateAsync(file)
        toast.success(`แนบ ${file.name} แล้ว`)
      } catch (error) {
        toast.error(`${file.name}: ${errorMessage(error)}`)
      }
    }
  }

  function onDrop(event: DragEvent) {
    event.preventDefault()
    setDragging(false)
    if (!upload.isPending) void uploadFiles(event.dataTransfer.files)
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
    <section className={cardClass}>
      <h2 className="font-semibold">{text.heading}</h2>
      <p className="mb-3 text-sm text-slate-500">{text.hint}</p>

      {!props.readOnly && (
        <label
          data-testid="attachment-dropzone"
          className={`mb-3 flex cursor-pointer flex-col items-center justify-center gap-1 rounded-lg border-2 border-dashed px-4 py-5 text-center text-sm ${
            dragging ? 'border-brand-600 bg-brand-50' : 'border-slate-300 hover:border-brand-500 hover:bg-slate-50'
          } ${upload.isPending ? 'pointer-events-none opacity-60' : ''}`}
          onDragOver={(event) => {
            event.preventDefault()
            setDragging(true)
          }}
          onDragLeave={() => setDragging(false)}
          onDrop={onDrop}
        >
          <input
            type="file"
            aria-label="แนบไฟล์"
            className="sr-only"
            multiple
            accept={ATTACHMENT_ACCEPT}
            disabled={upload.isPending}
            onChange={(event) => {
              void uploadFiles(event.target.files)
              event.target.value = ''
            }}
          />
          {upload.isPending ? (
            <span className="font-semibold text-slate-700">กำลังอัปโหลด…</span>
          ) : (
            <>
              <span className="inline-flex items-center gap-1 rounded-md bg-brand-700 px-3 py-2 font-semibold text-white">
                <span aria-hidden="true">＋</span>
                <span>เพิ่มรูป/เอกสาร</span>
              </span>
              <span className="text-slate-500">หรือลากไฟล์มาวางที่นี่</span>
            </>
          )}
          <span className="text-xs text-slate-500">JPG, PNG, WEBP หรือ PDF ไม่เกิน 10 MB ต่อไฟล์ เลือกได้หลายไฟล์</span>
        </label>
      )}

      {attachments.isLoading && <Spinner />}
      {attachments.data?.length === 0 && (
        <p className="text-sm text-slate-500">{props.readOnly ? text.none : 'ยังไม่มีไฟล์ เพิ่มได้จากปุ่มด้านบน'}</p>
      )}
      <ul className="divide-y divide-slate-100">
        {attachments.data?.map((attachment) => (
          <li key={attachment.id} className="flex flex-wrap items-center gap-3 py-2">
            <button type="button" tabIndex={-1} onClick={() => void view(attachment)}>
              {isImage(attachment) ? (
                <Thumbnail path={path} attachment={attachment} />
              ) : (
                <div className="flex h-16 w-16 items-center justify-center rounded border border-slate-200 text-xs font-semibold text-red-700">
                  PDF
                </div>
              )}
            </button>
            <div className="min-w-0 flex-1">
              <p className="break-all text-sm font-medium text-slate-800">{attachment.fileName}</p>
              <p className="text-xs text-slate-500">
                {formatSize(attachment.sizeBytes)} · {formatThaiDate(attachment.createdAt.slice(0, 10))}
              </p>
            </div>
            <div className="flex gap-3">
              <button type="button" className={linkButton} onClick={() => void view(attachment)}>
                เปิดดู
              </button>
              <button type="button" className={linkButton} onClick={() => void download(attachment)}>
                ดาวน์โหลด
              </button>
              {!props.readOnly && (
                <button type="button" className={dangerLinkButton} onClick={() => setDeleting(attachment)}>
                  ลบ
                </button>
              )}
            </div>
          </li>
        ))}
      </ul>

      {previewing && <ImagePreview path={path} attachment={previewing} onClose={() => setPreviewing(null)} />}

      {deleting && (
        <ConfirmDialog
          title="ลบไฟล์แนบ"
          message={`ลบ ${deleting.fileName} ออกจาก${text.from}?`}
          confirmLabel="ยืนยันการลบ"
          busy={remove.isPending}
          onConfirm={() => void confirmDelete()}
          onCancel={() => setDeleting(null)}
        />
      )}
    </section>
  )
}
