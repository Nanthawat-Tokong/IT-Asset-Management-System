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
import { loanStatusLabel } from '../../lib/labels'
import type { LoanRequestDto, LoanStatus } from '../../types/api'
import { useAssetList } from '../assets/api'
import { useLoanAction, useLoanQueue } from './api'

const PAGE_SIZE = 20
type Dialog = { kind: 'approve' | 'reject' | 'return'; loan: LoanRequestDto }

function Buttons({ busy, onClose, disabled }: { busy: boolean; onClose(): void; disabled?: boolean }) {
  return (
    <div className="mt-5 flex justify-end gap-2">
      <button type="button" className={secondaryButton} onClick={onClose}>
        ยกเลิก
      </button>
      <button type="submit" className={primaryButton} disabled={busy || disabled}>
        บันทึก
      </button>
    </div>
  )
}

function DecisionDialog({ kind, loan, onClose }: { kind: 'approve' | 'reject'; loan: LoanRequestDto; onClose(): void }) {
  const action = useLoanAction(loan.id)
  const [assetId, setAssetId] = useState('')
  const [note, setNote] = useState('')
  const spare = useAssetList({ status: 'SPARE', categoryId: loan.categoryId, pageSize: 100 })

  const submit = (event: React.FormEvent) => {
    event.preventDefault()
    const trimmed = note.trim()
    action.mutate(
      kind === 'approve'
        ? { action: 'approve', body: { assetId, note: trimmed || undefined } }
        : { action: 'reject', body: { note: trimmed } },
      {
        onSuccess: () => {
          toast.success(kind === 'approve' ? 'อนุมัติแล้ว' : 'ปฏิเสธแล้ว')
          onClose()
        },
        onError: (error) => toast.error(errorMessage(error)),
      },
    )
  }

  return (
    <Modal title={kind === 'approve' ? 'อนุมัติคำขอยืม' : 'ปฏิเสธคำขอยืม'} onClose={onClose}>
      <form onSubmit={submit} className="space-y-3">
        {kind === 'approve' && (
          <Field label="เครื่องที่ให้ยืม" required hint={spare.data?.items.length === 0 ? 'ไม่มีเครื่องสำรองในประเภทนี้' : undefined}>
            <select className={inputClass} value={assetId} onChange={(e) => setAssetId(e.target.value)}>
              <option value="">เลือกเครื่อง</option>
              {spare.data?.items.map((a) => (
                <option key={a.id} value={a.id}>
                  {`${a.assetCode} — ${a.brand} ${a.model}`}
                </option>
              ))}
            </select>
          </Field>
        )}
        <Field label={kind === 'approve' ? 'หมายเหตุ' : 'เหตุผล'} required={kind === 'reject'}>
          <textarea className={inputClass} rows={2} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
        </Field>
        <Buttons busy={action.isPending} onClose={onClose} disabled={kind === 'approve' ? !assetId : !note.trim()} />
      </form>
    </Modal>
  )
}

function ReturnDialog({ loan, onClose }: { loan: LoanRequestDto; onClose(): void }) {
  const action = useLoanAction(loan.id)
  return (
    <ConfirmDialog
      title="รับคืน"
      message={`บันทึกการรับคืน ${loan.assetCode ?? ''} จาก ${loan.requesterName}?`}
      confirmLabel="รับคืน"
      busy={action.isPending}
      onCancel={onClose}
      onConfirm={() =>
        action.mutate(
          { action: 'return', body: {} },
          {
            onSuccess: () => {
              toast.success('รับคืนแล้ว')
              onClose()
            },
            onError: (error) => toast.error(errorMessage(error)),
          },
        )
      }
    />
  )
}

export function LoanQueuePage() {
  const [status, setStatus] = useState<LoanStatus | ''>('PENDING')
  const [page, setPage] = useState(1)
  const [dialog, setDialog] = useState<Dialog | null>(null)
  const queue = useLoanQueue({ status: status || undefined, page, pageSize: PAGE_SIZE })

  const columns: Column<LoanRequestDto>[] = [
    { header: 'ผู้ขอ', cell: (l) => l.requesterName },
    { header: 'ประเภท', cell: (l) => l.categoryName },
    { header: 'วัตถุประสงค์', cell: (l) => l.purpose },
    { header: 'ช่วงเวลา', cell: (l) => `${formatThaiDate(l.startDate)} – ${formatThaiDate(l.dueDate)}` },
    {
      header: 'สถานะ',
      cell: (l) => (
        <>
          {loanStatusLabel[l.status]}
          {l.handoverToName && <span className="block text-xs text-gray-500">รอส่งต่อให้ {l.handoverToName}</span>}
        </>
      ),
    },
    // The loan carries only the code; /a/:code finds the asset and opens its page.
    { header: 'เครื่อง', cell: (l) => (l.assetCode ? <AssetCodeLink code={l.assetCode} to={`/a/${encodeURIComponent(l.assetCode)}`} /> : '-') },
    {
      header: '',
      cell: (l) => (
        <div className="flex gap-3">
          {l.status === 'PENDING' && (
            <>
              <button type="button" className={linkButton} onClick={() => setDialog({ kind: 'approve', loan: l })}>
                อนุมัติ
              </button>
              <button type="button" className={linkButton} onClick={() => setDialog({ kind: 'reject', loan: l })}>
                ปฏิเสธ
              </button>
            </>
          )}
          {l.status === 'APPROVED' && (
            <button type="button" className={linkButton} onClick={() => setDialog({ kind: 'return', loan: l })}>
              รับคืน
            </button>
          )}
        </div>
      ),
    },
  ]

  return (
    <>
      <PageHeader title="คำขอยืม" />
      <div className="mb-3 max-w-xs">
        <Field label="สถานะ">
          <select
            className={inputClass}
            value={status}
            onChange={(e) => {
              setStatus(e.target.value as LoanStatus | '')
              setPage(1)
            }}
          >
            <option value="">ทั้งหมด</option>
            {(Object.keys(loanStatusLabel) as LoanStatus[]).map((s) => (
              <option key={s} value={s}>
                {loanStatusLabel[s]}
              </option>
            ))}
          </select>
        </Field>
      </div>
      <DataTable columns={columns} rows={queue.data?.items} rowKey={(l) => l.id} isLoading={queue.isLoading} error={queue.error} emptyText="ไม่มีคำขอ" />
      {queue.data && queue.data.total > 0 && (
        <Pagination page={queue.data.page} pageSize={queue.data.pageSize} total={queue.data.total} onChange={setPage} />
      )}
      {dialog && dialog.kind !== 'return' && <DecisionDialog kind={dialog.kind} loan={dialog.loan} onClose={() => setDialog(null)} />}
      {dialog?.kind === 'return' && <ReturnDialog loan={dialog.loan} onClose={() => setDialog(null)} />}
    </>
  )
}
