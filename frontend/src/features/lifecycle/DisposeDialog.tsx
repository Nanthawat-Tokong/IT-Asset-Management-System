import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { Field } from '../../components/Field'
import { Modal } from '../../components/Modal'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { errorMessage } from '../../lib/forms'
import { disposalMethodLabel } from '../../lib/labels'
import type { AssetDetailDto, DisposalMethod } from '../../types/api'
import { useDepreciation, useDispose } from './api'

const METHODS = Object.keys(disposalMethodLabel) as DisposalMethod[]

function todayInBangkok(): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Bangkok' }).format(new Date())
}

function baht(value: number | null): string {
  return value === null ? '-' : value.toLocaleString('th-TH', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
}

export function DisposeDialog({ asset, onClose }: { asset: AssetDetailDto; onClose(): void }) {
  const dispose = useDispose(asset.id)
  const depreciation = useDepreciation(asset.id)
  const [method, setMethod] = useState<DisposalMethod>('DESTROY')
  const [reason, setReason] = useState('')
  const [doc, setDoc] = useState('')
  const [date, setDate] = useState(todayInBangkok())
  const [proceeds, setProceeds] = useState('')

  const submit = (event: FormEvent) => {
    event.preventDefault()
    dispose.mutate(
      {
        method,
        reason: reason.trim(),
        approvalDocNo: doc.trim(),
        disposedAt: date,
        proceeds: proceeds === '' ? undefined : Number(proceeds),
      },
      {
        onSuccess: () => {
          toast.success('จำหน่ายทรัพย์สินแล้ว')
          onClose()
        },
        onError: (error) => toast.error(errorMessage(error)),
      },
    )
  }

  return (
    <Modal title="จำหน่ายทรัพย์สิน" onClose={onClose}>
      <form onSubmit={submit} className="space-y-3">
        <p className="rounded-md bg-amber-50 p-2 text-sm text-amber-900">
          จำหน่าย {asset.assetCode} แล้วจะแก้ไขไม่ได้อีก ล้างผู้ถือ และปิดคำขอยืม/งานซ่อมที่ค้างอยู่
        </p>
        <p className="text-sm">
          มูลค่าตามบัญชีวันนี้: <strong>{baht(depreciation.data?.bookValue ?? null)}</strong> บาท
        </p>
        <Field label="วิธีจำหน่าย" required>
          <select className={inputClass} value={method} onChange={(e) => setMethod(e.target.value as DisposalMethod)}>
            {METHODS.map((m) => (
              <option key={m} value={m}>
                {disposalMethodLabel[m]}
              </option>
            ))}
          </select>
        </Field>
        <Field label="เหตุผล" required>
          <textarea className={inputClass} rows={2} maxLength={1000} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Field>
        <Field label="เลขหนังสืออนุมัติ" required>
          <input className={inputClass} maxLength={100} value={doc} onChange={(e) => setDoc(e.target.value)} />
        </Field>
        <Field label="วันที่จำหน่าย" required>
          <input type="date" className={inputClass} value={date} max={todayInBangkok()} onChange={(e) => setDate(e.target.value)} />
        </Field>
        <Field label="เงินที่ได้ (บาท)">
          <input type="number" min="0" step="0.01" className={inputClass} value={proceeds} onChange={(e) => setProceeds(e.target.value)} />
        </Field>
        <div className="mt-5 flex justify-end gap-2">
          <button type="button" className={secondaryButton} onClick={onClose}>
            ยกเลิก
          </button>
          <button type="submit" className={primaryButton} disabled={dispose.isPending || !reason.trim() || !doc.trim() || !date}>
            จำหน่าย
          </button>
        </div>
      </form>
    </Modal>
  )
}
