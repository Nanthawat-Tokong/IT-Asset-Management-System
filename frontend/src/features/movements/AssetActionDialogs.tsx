import { useState, type FormEvent } from 'react'
import { toast } from 'sonner'
import { ConfirmDialog } from '../../components/ConfirmDialog'
import { Field } from '../../components/Field'
import { Modal } from '../../components/Modal'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { errorMessage } from '../../lib/forms'
import type { AssetDetailDto } from '../../types/api'
import { ALL_OPTIONS, departmentHooks, locationHooks } from '../masterdata/hooks'
import { UserPicker } from '../assets/UserPicker'
import { useAssetAction } from './api'

export type AssetActionKind = 'assign' | 'unassign' | 'transfer'

interface Props {
  asset: AssetDetailDto
  kind: AssetActionKind
  onClose(): void
}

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

export function AssetActionDialog({ asset, kind, onClose }: Props) {
  const action = useAssetAction(asset.id)
  const [holderId, setHolderId] = useState('')
  const [locationId, setLocationId] = useState('')
  const [departmentId, setDepartmentId] = useState('')
  const [note, setNote] = useState('')
  const locations = locationHooks.useList(ALL_OPTIONS)
  const departments = departmentHooks.useList(ALL_OPTIONS)

  const run = (payload: Parameters<typeof action.mutate>[0], message: string) =>
    action.mutate(payload, {
      onSuccess: () => {
        toast.success(message)
        onClose()
      },
      onError: (error) => toast.error(errorMessage(error)),
    })

  if (kind === 'unassign') {
    return (
      <ConfirmDialog
        title="คืนเข้าคลัง"
        message={`คืน ${asset.assetCode} เข้าคลัง (สถานะสำรอง) และล้างผู้ถือ?`}
        confirmLabel="คืนเข้าคลัง"
        busy={action.isPending}
        onConfirm={() => run({ action: 'unassign', body: {} }, 'คืนเข้าคลังแล้ว')}
        onCancel={onClose}
      />
    )
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    const trimmed = note.trim() || undefined
    if (kind === 'assign') {
      run({ action: 'assign', body: { holderId, note: trimmed } }, 'มอบหมายแล้ว')
    } else {
      run(
        {
          action: 'transfer',
          body: {
            toLocationId: locationId || undefined,
            toDepartmentId: departmentId || undefined,
            toHolderId: holderId || undefined,
            note: trimmed,
          },
        },
        'โอนย้ายแล้ว',
      )
    }
  }

  return (
    <Modal title={kind === 'assign' ? 'มอบหมาย' : 'โอนย้าย'} onClose={onClose}>
      <form onSubmit={submit} className="space-y-3">
        {(kind === 'assign' || asset.status === 'IN_USE') && (
          <Field label={kind === 'assign' ? 'ผู้ถือ' : 'ผู้ถือใหม่'} required={kind === 'assign'}>
            <UserPicker value={holderId} onChange={setHolderId} />
          </Field>
        )}
        {kind === 'transfer' && (
          <>
            <Field label="สถานที่ใหม่">
              <select className={inputClass} value={locationId} onChange={(e) => setLocationId(e.target.value)}>
                <option value="">ไม่เปลี่ยน</option>
                {locations.data?.items
                  .filter((l) => l.isActive && l.id !== asset.locationId)
                  .map((l) => (
                    <option key={l.id} value={l.id}>
                      {l.name}
                    </option>
                  ))}
              </select>
            </Field>
            <Field label="หน่วยงานใหม่">
              <select className={inputClass} value={departmentId} onChange={(e) => setDepartmentId(e.target.value)}>
                <option value="">ไม่เปลี่ยน</option>
                {departments.data?.items
                  .filter((d) => d.isActive && d.id !== asset.departmentId)
                  .map((d) => (
                    <option key={d.id} value={d.id}>
                      {d.name}
                    </option>
                  ))}
              </select>
            </Field>
          </>
        )}
        <Field label="หมายเหตุ">
          <textarea className={inputClass} rows={2} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
        </Field>
        <Buttons
          busy={action.isPending}
          onClose={onClose}
          disabled={kind === 'assign' ? !holderId : !holderId && !locationId && !departmentId}
        />
      </form>
    </Modal>
  )
}
