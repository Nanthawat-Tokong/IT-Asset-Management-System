import { useState, type FormEvent, type ReactNode } from 'react'
import { Field } from '../../components/Field'
import { Modal } from '../../components/Modal'
import { StatusBadge } from '../../components/StatusBadge'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { ApiError } from '../../lib/api'
import { errorMessage } from '../../lib/forms'
import type { BulkBody, BulkItemResult, BulkKind, BulkPlace, BulkResult } from '../../types/api'
import { UserPicker } from '../assets/UserPicker'
import { ALL_OPTIONS, departmentHooks, locationHooks } from '../masterdata/hooks'
import { useBulkExecute, useBulkPreview } from './api'

const TITLES: Record<BulkKind, string> = {
  transfer: 'โอนย้ายหลายรายการ',
  assign: 'มอบหมายหลายรายการ',
  unassign: 'รับคืนหลายรายการ',
}

const NOTE_MAX = 500

interface Props {
  kind: BulkKind
  assetIds: string[]
  onClose(): void
  /** Called with the assets that were changed, once the result has been shown. */
  onDone(succeededIds: string[]): void
}

/** Shows an API error with its field messages, which say what to fix (e.g. a target that was just deactivated). */
function describe(error: unknown): string {
  if (error instanceof ApiError && error.errors) return Object.values(error.errors).flat().join(' ')
  return errorMessage(error)
}

/** "before → after" when the value changes, otherwise just the value. */
function change(before: ReactNode, after: ReactNode, same: boolean) {
  return same ? before : <>{before} → {after}</>
}

function text(before: string, after: string) {
  return before === after ? before : `${before} → ${after}`
}

function PlaceCells({ from, to }: { from: BulkPlace; to: BulkPlace }) {
  return (
    <>
      <td className="px-2 py-1">{text(from.location, to.location)}</td>
      <td className="px-2 py-1">{text(from.department ?? '-', to.department ?? '-')}</td>
      <td className="px-2 py-1">{text(from.holder ?? '-', to.holder ?? '-')}</td>
      <td className="px-2 py-1">{change(<StatusBadge status={from.status} />, <StatusBadge status={to.status} />, from.status === to.status)}</td>
    </>
  )
}

function ItemsTable({ label, items, passing }: { label: string; items: BulkItemResult[]; passing: boolean }) {
  if (items.length === 0) return null
  return (
    <section className="space-y-1">
      <h3 className="text-sm font-semibold">{label}</h3>
      <div className="max-h-64 overflow-auto rounded-md border border-slate-200">
        <table aria-label={label} className="w-full text-left text-sm">
          <thead className="bg-slate-50">
            <tr>
              <th className="px-2 py-1">รหัส</th>
              <th className="px-2 py-1">ยี่ห้อ/รุ่น</th>
              {passing ? (
                <>
                  <th className="px-2 py-1">สถานที่</th>
                  <th className="px-2 py-1">หน่วยงาน</th>
                  <th className="px-2 py-1">ผู้ถือ</th>
                  <th className="px-2 py-1">สถานะ</th>
                </>
              ) : (
                <th className="px-2 py-1">เหตุผล</th>
              )}
            </tr>
          </thead>
          <tbody>
            {items.map((item) => (
              <tr key={item.assetId} className="border-t border-slate-100">
                <td className="whitespace-nowrap px-2 py-1">{item.assetCode ?? '-'}</td>
                <td className="px-2 py-1">{item.description ?? '-'}</td>
                {passing && item.from && item.to ? (
                  <PlaceCells from={item.from} to={item.to} />
                ) : (
                  <td className="px-2 py-1 text-red-700">{item.reason}</td>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  )
}

/** Bulk transfer, assign or return: fill in, check the summary from the server, then confirm. */
export function BulkActionDialog({ kind, assetIds, onClose, onDone }: Props) {
  const preview = useBulkPreview()
  const execute = useBulkExecute()
  const [locationId, setLocationId] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const [holderId, setHolderId] = useState('')
  const [note, setNote] = useState('')
  const [summary, setSummary] = useState<BulkResult | null>(null)
  const [result, setResult] = useState<BulkResult | null>(null)
  const [error, setError] = useState<string | null>(null)
  const locations = locationHooks.useList(ALL_OPTIONS)
  const departments = departmentHooks.useList(ALL_OPTIONS)

  const ready = kind === 'transfer' ? Boolean(locationId || departmentId) : kind === 'assign' ? Boolean(holderId) : true

  const body = (ids: string[] = assetIds): BulkBody => ({
    assetIds: ids,
    ...(kind === 'transfer' && { toLocationId: locationId || undefined, toDepartmentId: departmentId || undefined }),
    ...(kind === 'assign' && { holderId }),
    note: note.trim() || undefined,
  })

  const check = (event: FormEvent) => {
    event.preventDefault()
    setError(null)
    preview.mutate({ kind, body: body() }, { onSuccess: setSummary, onError: (e) => setError(describe(e)) })
  }

  const confirm = () => {
    if (execute.isPending) return
    setError(null)
    // Only what the summary listed as passing: an asset shown as skipped must not change, even if it became eligible since.
    const passingIds = summary?.items.filter((i) => i.ok).map((i) => i.assetId) ?? []
    execute.mutate({ kind, body: body(passingIds) }, { onSuccess: setResult, onError: (e) => setError(describe(e)) })
  }

  const finish = () => {
    if (result) onDone(result.items.filter((i) => i.ok).map((i) => i.assetId))
    onClose()
  }

  const errorBox = error && (
    <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
      {error}
    </p>
  )

  if (result) {
    return (
      <Modal title={TITLES[kind]} onClose={finish} wide>
        <div className="space-y-4">
          <p className="font-semibold">{`สำเร็จ ${result.succeeded} รายการ · ข้าม ${result.skipped} รายการ`}</p>
          <ItemsTable label="รายการที่ข้าม" items={result.items.filter((i) => !i.ok)} passing={false} />
          <div className="flex justify-end">
            <button type="button" className={primaryButton} onClick={finish}>
              เสร็จสิ้น
            </button>
          </div>
        </div>
      </Modal>
    )
  }

  if (summary) {
    const passing = summary.items.filter((i) => i.ok)
    return (
      <Modal title={TITLES[kind]} onClose={onClose} wide busy={execute.isPending}>
        <div className="space-y-4">
          <p className="font-semibold">{`เลือก ${summary.items.length} รายการ · ผ่าน ${summary.succeeded} · ไม่ผ่าน ${summary.skipped}`}</p>
          {note.trim() && <p className="text-sm text-slate-600">หมายเหตุ: {note.trim()}</p>}
          <ItemsTable label="รายการที่จะดำเนินการ" items={passing} passing />
          <ItemsTable label="รายการที่ข้าม" items={summary.items.filter((i) => !i.ok)} passing={false} />
          {errorBox}
          <div className="flex justify-end gap-2">
            <button type="button" className={secondaryButton} disabled={execute.isPending} onClick={() => setSummary(null)}>
              ย้อนกลับ
            </button>
            <button type="button" className={primaryButton} disabled={passing.length === 0 || execute.isPending} onClick={confirm}>
              {`ยืนยันดำเนินการ ${passing.length} รายการ`}
            </button>
          </div>
        </div>
      </Modal>
    )
  }

  return (
    <Modal title={TITLES[kind]} onClose={onClose}>
      <form onSubmit={check} className="space-y-3">
        <p className="text-sm text-slate-600">{`ทรัพย์สินที่เลือก ${assetIds.length} รายการ`}</p>
        {kind === 'transfer' && (
          <>
            <Field label="สถานที่ปลายทาง">
              <select className={inputClass} value={locationId} onChange={(e) => setLocationId(e.target.value)}>
                <option value="">ไม่เปลี่ยน</option>
                {locations.data?.items.filter((l) => l.isActive).map((l) => (
                  <option key={l.id} value={l.id}>
                    {l.name}
                  </option>
                ))}
              </select>
            </Field>
            <Field label="หน่วยงานปลายทาง">
              <select className={inputClass} value={departmentId} onChange={(e) => setDepartmentId(e.target.value)}>
                <option value="">ไม่เปลี่ยน</option>
                {departments.data?.items.filter((d) => d.isActive).map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>
            </Field>
          </>
        )}
        {kind === 'assign' && (
          <Field label="ผู้ถือ" required>
            <UserPicker value={holderId} onChange={setHolderId} />
          </Field>
        )}
        <Field label="หมายเหตุ">
          <textarea className={inputClass} rows={2} maxLength={NOTE_MAX} value={note} onChange={(e) => setNote(e.target.value)} />
        </Field>
        {errorBox}
        <div className="flex justify-end gap-2">
          <button type="button" className={secondaryButton} onClick={onClose}>
            ยกเลิก
          </button>
          <button type="submit" className={primaryButton} disabled={!ready || preview.isPending}>
            ตรวจสอบรายการ
          </button>
        </div>
      </form>
    </Modal>
  )
}
