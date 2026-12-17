import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { Field } from '../../components/Field'
import { Modal } from '../../components/Modal'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { errorMessage } from '../../lib/forms'
import { ALL_OPTIONS, categoryHooks } from '../masterdata/hooks'
import { todayInBangkok } from '../assets/warranty'
import { useCreateLoan, useReportMyRepair } from './api'

function Buttons({ busy, disabled, onClose }: { busy: boolean; disabled: boolean; onClose(): void }) {
  return (
    <div className="mt-5 flex justify-end gap-2">
      <button type="button" className={secondaryButton} onClick={onClose}>
        ยกเลิก
      </button>
      <button type="submit" className={primaryButton} disabled={busy || disabled}>
        ส่งคำขอ
      </button>
    </div>
  )
}

export function LoanRequestDialog({ onClose }: { onClose(): void }) {
  const create = useCreateLoan()
  const categories = categoryHooks.useList(ALL_OPTIONS)
  const today = todayInBangkok()
  const [categoryId, setCategoryId] = useState('')
  const [purpose, setPurpose] = useState('')
  const [startDate, setStartDate] = useState(today)
  const [dueDate, setDueDate] = useState(today)
  const dateError = dueDate < startDate ? 'วันที่คืนต้องไม่ก่อนวันที่ยืม' : startDate < today ? 'วันที่ยืมต้องไม่ก่อนวันนี้' : undefined

  const submit = (event: FormEvent) => {
    event.preventDefault()
    create.mutate(
      { categoryId, purpose: purpose.trim(), startDate, dueDate },
      {
        onSuccess: () => {
          toast.success('ส่งคำขอยืมแล้ว')
          onClose()
        },
        onError: (error) => toast.error(errorMessage(error)),
      },
    )
  }

  return (
    <Modal title="ขอยืมอุปกรณ์" onClose={onClose}>
      <form onSubmit={submit} className="space-y-3">
        <Field label="ประเภทที่ต้องการ" required>
          <select className={inputClass} value={categoryId} onChange={(e) => setCategoryId(e.target.value)}>
            <option value="">เลือกประเภท</option>
            {categories.data?.items
              .filter((c) => c.isActive && c.kind === 'HARDWARE')
              .map((c) => (
                <option key={c.id} value={c.id}>
                  {c.name}
                </option>
              ))}
          </select>
        </Field>
        <Field label="วัตถุประสงค์" required>
          <textarea className={inputClass} rows={2} maxLength={500} value={purpose} onChange={(e) => setPurpose(e.target.value)} />
        </Field>
        <Field label="วันที่ยืม" required>
          <input className={inputClass} type="date" min={today} value={startDate} onChange={(e) => setStartDate(e.target.value)} />
        </Field>
        <Field label="วันที่คืน" required error={dateError}>
          <input className={inputClass} type="date" min={startDate} value={dueDate} onChange={(e) => setDueDate(e.target.value)} />
        </Field>
        <Buttons busy={create.isPending} disabled={!categoryId || !purpose.trim() || Boolean(dateError)} onClose={onClose} />
      </form>
    </Modal>
  )
}

export function RepairDialog({ assetId, assetCode, onClose }: { assetId: string; assetCode: string; onClose(): void }) {
  const report = useReportMyRepair()
  const [symptom, setSymptom] = useState('')

  const submit = (event: FormEvent) => {
    event.preventDefault()
    report.mutate(
      { assetId, symptom: symptom.trim() },
      {
        onSuccess: () => {
          toast.success('แจ้งซ่อมแล้ว')
          onClose()
        },
        onError: (error) => toast.error(errorMessage(error)),
      },
    )
  }

  return (
    <Modal title={`แจ้งซ่อม ${assetCode}`} onClose={onClose}>
      <form onSubmit={submit} className="space-y-3">
        <Field label="อาการ" required>
          <textarea className={inputClass} rows={3} maxLength={1000} value={symptom} onChange={(e) => setSymptom(e.target.value)} />
        </Field>
        <Buttons busy={report.isPending} disabled={!symptom.trim()} onClose={onClose} />
      </form>
    </Modal>
  )
}
