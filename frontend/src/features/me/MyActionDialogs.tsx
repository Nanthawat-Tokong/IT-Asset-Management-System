import { useEffect, useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { Field } from '../../components/Field'
import { Modal } from '../../components/Modal'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { errorMessage } from '../../lib/forms'
import { ALL_OPTIONS, categoryHooks } from '../masterdata/hooks'
import { todayInBangkok } from '../assets/warranty'
import { useCreateLoan, useHandoverCandidates, useOfferHandover, useReportMyRepair } from './api'

function Buttons({ busy, disabled, onClose, label = 'ส่งคำขอ' }: { busy: boolean; disabled: boolean; onClose(): void; label?: string }) {
  return (
    <div className="mt-5 flex justify-end gap-2">
      <button type="button" className={secondaryButton} onClick={onClose}>
        ยกเลิก
      </button>
      <button type="submit" className={primaryButton} disabled={busy || disabled}>
        {label}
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

/** The borrower hands a borrowed asset on: pick the person by name; they must accept it before it moves. */
export function HandoverDialog({ loanId, assetCode, onClose }: { loanId: string; assetCode: string; onClose(): void }) {
  const offer = useOfferHandover()
  const [search, setSearch] = useState('')
  const [query, setQuery] = useState('')
  const [toUserId, setToUserId] = useState('')
  const [note, setNote] = useState('')
  const [missing, setMissing] = useState(false)
  const candidates = useHandoverCandidates(query, query.length > 0)

  // Ask the server once typing pauses, not on every key.
  useEffect(() => {
    const timer = setTimeout(() => setQuery(search.trim()), 300)
    return () => clearTimeout(timer)
  }, [search])

  const submit = (event: FormEvent) => {
    event.preventDefault()
    if (!toUserId) {
      setMissing(true)
      return
    }
    offer.mutate(
      { loanId, toUserId, note: note.trim() || null },
      {
        onSuccess: () => {
          toast.success('ส่งต่อแล้ว รอผู้รับกดรับ')
          onClose()
        },
        onError: (error) => toast.error(errorMessage(error)),
      },
    )
  }

  return (
    <Modal title={`ส่งต่อ ${assetCode}`} onClose={onClose} busy={offer.isPending}>
      <form noValidate className="space-y-4" onSubmit={submit}>
        <p className="text-sm text-gray-600">
          ผู้รับต้องกดรับก่อน ทรัพย์สินจึงจะย้ายไปอยู่ในชื่อเขา วันกำหนดคืนยังเป็นวันเดิม
        </p>
        <input
          type="search"
          aria-label="ค้นหาชื่อผู้รับ"
          placeholder="พิมพ์ชื่อผู้รับ"
          className={inputClass}
          autoFocus
          value={search}
          onChange={(e) => {
            setSearch(e.target.value)
            // A new search replaces the list: never send the offer to someone no longer on screen.
            setToUserId('')
          }}
        />
        <fieldset>
          <legend className="sr-only">ผู้รับ</legend>
          {query && candidates.data?.length === 0 && <p className="text-sm text-gray-500">ไม่พบชื่อนี้</p>}
          <ul className="max-h-56 space-y-1 overflow-y-auto">
            {candidates.data?.map((person) => (
              <li key={person.id}>
                <label className="flex cursor-pointer items-center gap-3 rounded-lg px-3 py-2 text-sm hover:bg-gray-100">
                  <input
                    type="radio"
                    name="handover-to"
                    value={person.id}
                    checked={toUserId === person.id}
                    onChange={() => {
                      setToUserId(person.id)
                      setMissing(false)
                    }}
                  />
                  <span>
                    {person.fullName}
                    {person.departmentName && <span className="ml-2 text-gray-500">{person.departmentName}</span>}
                  </span>
                </label>
              </li>
            ))}
          </ul>
          {missing && (
            <p role="alert" className="mt-1.5 text-sm text-red-600">
              กรุณาเลือกผู้รับ
            </p>
          )}
        </fieldset>
        <Field label="หมายเหตุ">
          <textarea className={inputClass} rows={2} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
        </Field>
        <Buttons busy={offer.isPending} disabled={false} onClose={onClose} label="ส่งต่อ" />
      </form>
    </Modal>
  )
}
