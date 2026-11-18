import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { Field } from '../../components/Field'
import { Modal } from '../../components/Modal'
import { inputClass, primaryButton, secondaryButton } from '../../components/styles'
import { apiFetch } from '../../lib/api'
import { submitWithErrors } from '../../lib/forms'
import type { UserDto } from '../../types/api'

const schema = z.object({ newPassword: z.string().min(8, 'รหัสผ่านต้องมีอย่างน้อย 8 ตัวอักษร') })

type ResetValues = z.infer<typeof schema>

interface ResetPasswordDialogProps {
  user: Pick<UserDto, 'id' | 'username' | 'fullName'>
  onClose: () => void
}

export function ResetPasswordDialog({ user, onClose }: ResetPasswordDialogProps) {
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<ResetValues>({ resolver: zodResolver(schema), defaultValues: { newPassword: '' } })

  const submit = handleSubmit((values) =>
    submitWithErrors(setError, async () => {
      await apiFetch<void>(`/users/${user.id}/reset-password`, { method: 'POST', json: values })
      toast.success('รีเซ็ตรหัสผ่านแล้ว')
      onClose()
    }),
  )

  return (
    <Modal title={`รีเซ็ตรหัสผ่าน: ${user.fullName}`} onClose={onClose}>
      <form noValidate className="space-y-4" onSubmit={submit}>
        <p className="text-sm text-slate-600">
          ผู้ใช้ {user.username} จะถูกออกจากระบบ และต้องเปลี่ยนรหัสผ่านเมื่อเข้าสู่ระบบครั้งถัดไป
        </p>
        <Field label="รหัสผ่านใหม่" required error={errors.newPassword?.message}>
          <input className={inputClass} type="password" autoComplete="new-password" autoFocus {...register('newPassword')} />
        </Field>
        <div className="flex justify-end gap-2">
          <button type="button" className={secondaryButton} onClick={onClose}>
            ยกเลิก
          </button>
          <button type="submit" className={primaryButton} disabled={isSubmitting}>
            รีเซ็ตรหัสผ่าน
          </button>
        </div>
      </form>
    </Modal>
  )
}
