import { useState } from 'react'
import { toast } from 'sonner'
import { AssetCodeLink } from '../../components/AssetCodeLink'
import { ConfirmDialog } from '../../components/ConfirmDialog'
import { DataTable, type Column } from '../../components/DataTable'
import { Field } from '../../components/Field'
import { Modal } from '../../components/Modal'
import { PageHeader } from '../../components/PageHeader'
import { Pagination } from '../../components/Pagination'
import { inputClass, linkButton, primaryButton, secondaryButton } from '../../components/styles'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { maintenanceStatusLabel } from '../../lib/labels'
import type { MaintenanceDto, MaintenanceStatus } from '../../types/api'
import { todayInBangkok } from '../assets/warranty'
import { useMaintenanceAction, useMaintenanceQueue, type MaintenanceAction } from './api'

const PAGE_SIZE = 20
type Kind = 'start' | 'send-to-vendor' | 'resolve' | 'cancel'

function inWarranty(job: MaintenanceDto): boolean {
  return job.warrantyEnd !== null && job.warrantyEnd >= todayInBangkok()
}

function ActionDialog({ kind, job, onClose }: { kind: Kind; job: MaintenanceDto; onClose(): void }) {
  const mutation = useMaintenanceAction(job.id)
  const [ticket, setTicket] = useState('')
  const [resolution, setResolution] = useState('')
  const [cost, setCost] = useState('')

  const run = (payload: MaintenanceAction, message: string) =>
    mutation.mutate(payload, {
      onSuccess: () => {
        toast.success(message)
        onClose()
      },
      onError: (error) => toast.error(errorMessage(error)),
    })

  if (kind === 'start' || kind === 'cancel') {
    const start = kind === 'start'
    return (
      <ConfirmDialog
        title={start ? 'รับงานซ่อม' : 'ยกเลิกงานซ่อม'}
        message={start ? `รับงานซ่อม ${job.assetCode} (สถานะทรัพย์สินจะเป็น "ซ่อม")?` : `ยกเลิกงานซ่อม ${job.assetCode}?`}
        confirmLabel={start ? 'รับงาน' : 'ยกเลิกงาน'}
        busy={mutation.isPending}
        onCancel={onClose}
        onConfirm={() => run(start ? { action: 'start', body: {} } : { action: 'cancel', body: {} }, start ? 'รับงานแล้ว' : 'ยกเลิกแล้ว')}
      />
    )
  }

  const submit = (event: React.FormEvent) => {
    event.preventDefault()
    if (kind === 'send-to-vendor') {
      run({ action: 'send-to-vendor', body: { vendorTicketNo: ticket.trim() } }, 'บันทึกการส่งผู้ขายแล้ว')
    } else {
      run({ action: 'resolve', body: { resolution: resolution.trim(), cost: cost === '' ? undefined : Number(cost) } }, 'บันทึกผลการซ่อมแล้ว')
    }
  }

  return (
    <Modal title={kind === 'send-to-vendor' ? 'ส่งผู้ขาย (อยู่ในประกัน)' : 'บันทึกผลการซ่อม'} onClose={onClose}>
      <form onSubmit={submit} className="space-y-3">
        {kind === 'send-to-vendor' ? (
          <>
            <p className="text-sm">
              Service Desk: <strong>{job.serviceDeskPhone ?? '-'}</strong>
              <br />
              สัญญา: <strong>{job.contractNo ?? '-'}</strong>
            </p>
            <Field label="เลขใบงานของผู้ขาย" required>
              <input className={inputClass} value={ticket} maxLength={100} onChange={(e) => setTicket(e.target.value)} />
            </Field>
          </>
        ) : (
          <>
            <Field label="ผลการซ่อม" required>
              <textarea className={inputClass} rows={3} maxLength={1000} value={resolution} onChange={(e) => setResolution(e.target.value)} />
            </Field>
            <Field label="ค่าใช้จ่าย (บาท)">
              <input className={inputClass} type="number" min="0" step="0.01" value={cost} onChange={(e) => setCost(e.target.value)} />
            </Field>
          </>
        )}
        <div className="mt-5 flex justify-end gap-2">
          <button type="button" className={secondaryButton} onClick={onClose}>
            ยกเลิก
          </button>
          <button
            type="submit"
            className={primaryButton}
            disabled={mutation.isPending || (kind === 'send-to-vendor' ? !ticket.trim() : !resolution.trim())}
          >
            บันทึก
          </button>
        </div>
      </form>
    </Modal>
  )
}

export function MaintenanceQueuePage() {
  const [status, setStatus] = useState<MaintenanceStatus | ''>('')
  const [page, setPage] = useState(1)
  const [dialog, setDialog] = useState<{ kind: Kind; job: MaintenanceDto } | null>(null)
  const queue = useMaintenanceQueue({ status: status || undefined, page, pageSize: PAGE_SIZE })

  const open = (kind: Kind, job: MaintenanceDto) => setDialog({ kind, job })
  const columns: Column<MaintenanceDto>[] = [
    {
      header: 'ทรัพย์สิน',
      cell: (j) => (
        <>
          <AssetCodeLink code={j.assetCode} to={`/assets/${j.assetId}`} /> {j.assetName}
        </>
      ),
    },
    { header: 'อาการ', cell: (j) => j.symptom },
    { header: 'ผู้แจ้ง', cell: (j) => j.reportedByName },
    { header: 'แจ้งเมื่อ', cell: (j) => formatThaiDate(j.reportedAt) },
    { header: 'สถานะ', cell: (j) => maintenanceStatusLabel[j.status] },
    { header: 'เลขใบงาน', cell: (j) => j.vendorTicketNo ?? '-' },
    {
      header: '',
      cell: (j) => (
        <div className="flex flex-wrap gap-3">
          {j.status === 'OPEN' && (
            <button type="button" className={linkButton} onClick={() => open('start', j)}>
              รับงาน
            </button>
          )}
          {j.status === 'IN_PROGRESS' && inWarranty(j) && (
            <button type="button" className={linkButton} onClick={() => open('send-to-vendor', j)}>
              ส่งผู้ขาย
            </button>
          )}
          {(j.status === 'IN_PROGRESS' || j.status === 'SENT_TO_VENDOR') && (
            <button type="button" className={linkButton} onClick={() => open('resolve', j)}>
              เสร็จสิ้น
            </button>
          )}
          {(j.status === 'OPEN' || j.status === 'IN_PROGRESS' || j.status === 'SENT_TO_VENDOR') && (
            <button type="button" className={linkButton} onClick={() => open('cancel', j)}>
              ยกเลิก
            </button>
          )}
        </div>
      ),
    },
  ]

  return (
    <>
      <PageHeader title="งานซ่อม" />
      <div className="mb-3 max-w-xs">
        <Field label="สถานะ">
          <select
            className={inputClass}
            value={status}
            onChange={(e) => {
              setStatus(e.target.value as MaintenanceStatus | '')
              setPage(1)
            }}
          >
            <option value="">ทั้งหมด</option>
            {(Object.keys(maintenanceStatusLabel) as MaintenanceStatus[]).map((s) => (
              <option key={s} value={s}>
                {maintenanceStatusLabel[s]}
              </option>
            ))}
          </select>
        </Field>
      </div>
      <DataTable columns={columns} rows={queue.data?.items} rowKey={(j) => j.id} isLoading={queue.isLoading} error={queue.error} emptyText="ไม่มีงานซ่อม" />
      {queue.data && queue.data.total > 0 && (
        <Pagination page={queue.data.page} pageSize={queue.data.pageSize} total={queue.data.total} onChange={setPage} />
      )}
      {dialog && <ActionDialog kind={dialog.kind} job={dialog.job} onClose={() => setDialog(null)} />}
    </>
  )
}
