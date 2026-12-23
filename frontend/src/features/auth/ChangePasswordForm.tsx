import { zodResolver } from '@hookform/resolvers/zod'
import { useState, type ReactNode } from 'react'
import { useForm } from 'react-hook-form'
import { toast } from 'sonner'
import { z } from 'zod'
import { useAuth } from '../../auth/useAuth'
import { Field } from '../../components/Field'
import { PasswordInput } from '../../components/PasswordInput'
import { primaryButton } from '../../components/styles'
import { ApiError } from '../../lib/api'

const schema = z
  .object({
    currentPassword: z.string().min(1, 'กรุณากรอกรหัสผ่านปัจจุบัน'),
    newPassword: z.string().min(8, 'รหัสผ่านต้องมีอย่างน้อย 8 ตัวอักษร'),
    confirmPassword: z.string(),
  })
  .refine((values) => values.newPassword === values.confirmPassword, {
    path: ['confirmPassword'],
    message: 'รหัสผ่านยืนยันไม่ตรงกัน',
  })

type ChangePasswordValues = z.infer<typeof schema>

/**
 * The change-password form, used by the account settings page and by the full-screen page shown when a change is
 * required. `secondary` is the button beside "บันทึก" (cancel or sign out).
 */
export function ChangePasswordForm({ onDone, secondary }: { onDone?: () => void; secondary?: ReactNode }) {
  const { changePassword } = useAuth()
  const [serverError, setServerError] = useState<string | null>(null)
  const {
    register,
    handleSubmit,
    setError,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<ChangePasswordValues>({ resolver: zodResolver(schema) })

  const onSubmit = handleSubmit(async ({ currentPassword, newPassword }) => {
    setServerError(null)
    try {
      await changePassword(currentPassword, newPassword)
      toast.success('เปลี่ยนรหัสผ่านแล้ว')
      reset({ currentPassword: '', newPassword: '', confirmPassword: '' })
      onDone?.()
    } catch (error) {
      const fields = error instanceof ApiError ? error.errors : undefined
      if (fields?.currentPassword) setError('currentPassword', { message: fields.currentPassword[0] })
      if (fields?.newPassword) setError('newPassword', { message: fields.newPassword[0] })
      if (!fields) setServerError(error instanceof Error ? error.message : 'ไม่สามารถเปลี่ยนรหัสผ่านได้')
    }
  })

  return (
    <form onSubmit={onSubmit} noValidate className="space-y-4">
      {serverError && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
          {serverError}
        </p>
      )}
      <Field label="รหัสผ่านปัจจุบัน" error={errors.currentPassword?.message}>
        <PasswordInput autoComplete="current-password" {...register('currentPassword')} />
      </Field>
      <Field label="รหัสผ่านใหม่" error={errors.newPassword?.message}>
        <PasswordInput autoComplete="new-password" {...register('newPassword')} />
      </Field>
      <Field label="ยืนยันรหัสผ่านใหม่" error={errors.confirmPassword?.message}>
        <PasswordInput autoComplete="new-password" {...register('confirmPassword')} />
      </Field>
      <div className="flex gap-2">
        <button type="submit" className={`${primaryButton} flex-1`} disabled={isSubmitting}>
          บันทึก
        </button>
        {secondary}
      </div>
    </form>
  )
}
