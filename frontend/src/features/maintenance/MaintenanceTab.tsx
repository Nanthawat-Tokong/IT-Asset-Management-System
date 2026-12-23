import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { Field } from '../../components/Field'
import { Modal } from '../../components/Modal'
import { Spinner } from '../../components/Spinner'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { formatThaiDate } from '../../lib/dates'
import { errorMessage } from '../../lib/forms'
import { maintenanceStatusLabel } from '../../lib/labels'
import type { AssetDetailDto } from '../../types/api'
import { todayInBangkok } from '../assets/warranty'
import { useAssetMaintenance, useAssetMaintenanceAction } from './api'

type Kind = 'repair' | 'preventive'

function ReportDialog({ asset, kind, onClose }: { asset: AssetDetailDto; kind: Kind; onClose(): void }) {
  const mutation = useAssetMaintenanceAction()
  const [text, setText] = useState('')
  const [date, setDate] = useState(todayInBangkok())
  const [cost, setCost] = useState('')

  const submit = (event: FormEvent) => {
    event.preventDefault()
    mutation.mutate(
      kind === 'repair'
        ? { path: 'maintenance', body: { assetId: asset.id, symptom: text.trim() } }
        : {
            path: 'maintenance/preventive',
            body: { assetId: asset.id, performedOn: date, note: text.trim() || undefined, cost: cost === '' ? undefined : Number(cost) },
          },
      {
        onSuccess: () => {
          toast.success(kind === 'repair' ? 'แจ้งซ่อมแล้ว' : 'บันทึกการบำรุงรักษาแล้ว')
          onClose()
        },
        onError: (error) => toast.error(errorMessage(error)),
      },
    )
  }

  return (
    <Modal title={kind === 'repair' ? 'แจ้งซ่อม' : 'บันทึกบำรุงรักษาเชิงป้องกัน'} onClose={onClose}>
      <form onSubmit={submit} className="space-y-3">
        {kind === 'preventive' && (
          <Field label="วันที่ดำเนินการ" required>
            <input className={inputClass} type="date" max={todayInBangkok()} value={date} onChange={(e) => setDate(e.target.value)} />
          </Field>
        )}
        <Field label={kind === 'repair' ? 'อาการ' : 'รายละเอียด'} required={kind === 'repair'}>
          <textarea className={inputClass} rows={3} maxLength={1000} value={text} onChange={(e) => setText(e.target.value)} />
        </Field>
        {kind === 'preventive' && (
          <Field label="ค่าใช้จ่าย (บาท)">
            <input className={inputClass} type="number" min="0" step="0.01" value={cost} onChange={(e) => setCost(e.target.value)} />
          </Field>
        )}
        <div className="mt-5 flex justify-end gap-2">
          <button type="button" className={secondaryButton} onClick={onClose}>
            ยกเลิก
          </button>
          <button
            type="submit"
            className={primaryButton}
            disabled={mutation.isPending || (kind === 'repair' ? !text.trim() : !date)}
          >
            บันทึก
          </button>
        </div>
      </form>
    </Modal>
  )
}

export function MaintenanceTab({ asset }: { asset: AssetDetailDto }) {
  const jobs = useAssetMaintenance(asset.id)
  const [dialog, setDialog] = useState<Kind | null>(null)
  const editable = asset.status !== 'DISPOSED'

  return (
    <div className="space-y-3">
      {editable && (
        <div className="flex flex-wrap gap-2">
          <button type="button" className={secondaryButton} onClick={() => setDialog('repair')}>
            แจ้งซ่อม
          </button>
          <button type="button" className={secondaryButton} onClick={() => setDialog('preventive')}>
            บันทึกบำรุงรักษา
          </button>
        </div>
      )}
      {jobs.isLoading && <Spinner />}
      {jobs.error && (
        <p role="alert" className="text-sm text-red-700">
          {errorMessage(jobs.error)}
        </p>
      )}
      {jobs.data?.items.length === 0 && <p className="text-sm text-slate-600">ยังไม่มีงานซ่อมหรือบำรุงรักษา</p>}
      <ol className="space-y-3">
        {jobs.data?.items.map((job) => (
          <li key={job.id} className="rounded-xl border border-gray-200 bg-surface p-4 text-sm">
            <div className="flex flex-wrap justify-between gap-2">
              <span className="font-semibold">
                {job.kind === 'REPAIR' ? 'ซ่อม' : 'บำรุงรักษา'} — {maintenanceStatusLabel[job.status]}
              </span>
              <span className="text-slate-500">{formatThaiDate(job.reportedAt)}</span>
            </div>
            <p className="whitespace-pre-wrap">{job.symptom}</p>
            {job.resolution && <p className="whitespace-pre-wrap text-slate-600">ผล: {job.resolution}</p>}
            {job.cost !== null && <p className="text-slate-600">ค่าใช้จ่าย: {job.cost.toLocaleString('th-TH')} บาท</p>}
            <p className="text-slate-500">ผู้แจ้ง: {job.reportedByName}</p>
          </li>
        ))}
      </ol>
      {dialog && <ReportDialog asset={asset} kind={dialog} onClose={() => setDialog(null)} />}
    </div>
  )
}
