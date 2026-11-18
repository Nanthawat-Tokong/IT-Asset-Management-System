import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { ConfirmDialog } from '../../components/ConfirmDialog'
import { Field } from '../../components/Field'
import { FormActions } from '../../components/FormActions'
import { Modal } from '../../components/Modal'
import { inputClass, linkButton } from '../../components/styles'
import { errorMessage, submitWithErrors } from '../../lib/forms'
import type { AssetDetailDto } from '../../types/api'
import { revealLicenseKey, saveLicenseKey, useInvalidateAssets } from './api'

const MASK = '••••••••'

const schema = z.object({
  licenseKey: z.string().trim().min(1, 'กรุณาระบุ License Key').max(500, 'ต้องไม่เกิน 500 ตัวอักษร'),
})

type LicenseKeyValues = z.infer<typeof schema>

interface ChangeDialogProps {
  asset: AssetDetailDto
  onClose(): void
}

function ChangeLicenseKeyDialog({ asset, onClose }: ChangeDialogProps) {
  const invalidateAssets = useInvalidateAssets()
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<LicenseKeyValues>({ resolver: zodResolver(schema), defaultValues: { licenseKey: '' } })

  const submit = handleSubmit((values) =>
    submitWithErrors(setError, async () => {
      await saveLicenseKey(asset.id, values.licenseKey, asset.rowVersion)
      toast.success('บันทึก License Key แล้ว')
      onClose()
      await invalidateAssets()
    }),
  )

  return (
    <Modal title={asset.hasLicenseKey ? 'เปลี่ยน License Key' : 'เพิ่ม License Key'} onClose={onClose}>
      <form noValidate className="space-y-4" onSubmit={submit}>
        <Field label="License Key ใหม่" required error={errors.licenseKey?.message}>
          <input className={inputClass} type="password" autoComplete="new-password" autoFocus {...register('licenseKey')} />
        </Field>
        <FormActions busy={isSubmitting} onCancel={onClose} />
      </form>
    </Modal>
  )
}

/** The key stays masked until someone asks for it, and is kept only in this component while shown. */
export function LicenseKeyPanel({ asset }: { asset: AssetDetailDto }) {
  const invalidateAssets = useInvalidateAssets()
  const [revealed, setRevealed] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [dialog, setDialog] = useState<'change' | 'clear' | null>(null)
  const canChange = asset.status !== 'DISPOSED'

  async function run(action: () => Promise<void>) {
    setBusy(true)
    try {
      await action()
    } catch (error) {
      toast.error(errorMessage(error))
    } finally {
      setBusy(false)
    }
  }

  const reveal = () =>
    run(async () => {
      setRevealed((await revealLicenseKey(asset.id)).licenseKey)
    })

  const clear = () =>
    run(async () => {
      await saveLicenseKey(asset.id, null, asset.rowVersion)
      setDialog(null)
      toast.success('ล้าง License Key แล้ว')
      await invalidateAssets()
    })

  return (
    <div className="min-w-0">
      <dt className="text-xs text-slate-500">License Key</dt>
      <dd className="text-sm">
        <span className="break-all">{revealed ?? (asset.hasLicenseKey ? MASK : '-')}</span>
        <span className="mt-1 flex flex-wrap gap-3">
          {asset.hasLicenseKey &&
            (revealed === null ? (
              <button type="button" className={linkButton} disabled={busy} onClick={() => void reveal()}>
                ดูค่าเต็ม
              </button>
            ) : (
              <button type="button" className={linkButton} onClick={() => setRevealed(null)}>
                ซ่อน
              </button>
            ))}
          {canChange && (
            <button type="button" className={linkButton} onClick={() => setDialog('change')}>
              {asset.hasLicenseKey ? 'เปลี่ยน' : 'เพิ่ม'}
            </button>
          )}
          {canChange && asset.hasLicenseKey && (
            <button type="button" className={linkButton} onClick={() => setDialog('clear')}>
              ล้าง
            </button>
          )}
        </span>
      </dd>

      {dialog === 'change' && <ChangeLicenseKeyDialog asset={asset} onClose={() => setDialog(null)} />}
      {dialog === 'clear' && (
        <ConfirmDialog
          title="ล้าง License Key"
          message={`ต้องการล้าง License Key ของ ${asset.assetCode} ใช่หรือไม่`}
          confirmLabel="ล้าง License Key"
          busy={busy}
          onConfirm={() => void clear()}
          onCancel={() => setDialog(null)}
        />
      )}
    </div>
  )
}
