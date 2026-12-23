import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, useNavigate } from 'react-router'
import { toast } from 'sonner'
import { z } from 'zod'
import { useAuth } from '../../auth/useAuth'
import { Field } from '../../components/Field'
import { PasswordInput } from '../../components/PasswordInput'
import { primaryButton, secondaryButton } from '../../components/styles'
import { homePathFor } from '../../layout/nav'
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

export function ChangePasswordPage() {
  const { user, changePassword, logout } = useAuth()
  const navigate = useNavigate()
  const [serverError, setServerError] = useState<string | null>(null)
  const home = user ? homePathFor(user.role) : '/'
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<ChangePasswordValues>({ resolver: zodResolver(schema) })

  const onSubmit = handleSubmit(async ({ currentPassword, newPassword }) => {
    setServerError(null)
    try {
      await changePassword(currentPassword, newPassword)
      toast.success('เปลี่ยนรหัสผ่านแล้ว')
      navigate(home, { replace: true })
    } catch (error) {
      const fields = error instanceof ApiError ? error.errors : undefined
      if (fields?.currentPassword) setError('currentPassword', { message: fields.currentPassword[0] })
      if (fields?.newPassword) setError('newPassword', { message: fields.newPassword[0] })
      if (!fields) setServerError(error instanceof Error ? error.message : 'ไม่สามารถเปลี่ยนรหัสผ่านได้')
    }
  })

  if (user?.isDirectoryAccount) {
    return (
      <div className="flex min-h-screen items-center justify-center bg-slate-100 p-4 font-sans">
        <div className="w-full max-w-sm space-y-4 rounded-lg bg-surface p-6 shadow">
          <h1 className="text-lg font-semibold">เปลี่ยนรหัสผ่าน</h1>
          <p className="text-sm text-gray-700">
            ท่านเข้าสู่ระบบด้วยบัญชีขององค์กร รหัสผ่านจึงต้องเปลี่ยนที่ระบบบัญชีขององค์กร ไม่ใช่ในระบบนี้
          </p>
          <Link to={home} className={`${secondaryButton} w-full`}>
            กลับหน้าหลัก
          </Link>
        </div>
      </div>
    )
  }

  return (
    <div className="flex min-h-screen items-center justify-center bg-slate-100 p-4 font-sans">
      <form onSubmit={onSubmit} noValidate className="w-full max-w-sm space-y-4 rounded-lg bg-surface p-6 shadow">
        <h1 className="text-lg font-semibold">เปลี่ยนรหัสผ่าน</h1>
        {user?.mustChangePassword && (
          <p className="rounded-md bg-amber-50 p-3 text-sm text-amber-900">กรุณาเปลี่ยนรหัสผ่านก่อนเริ่มใช้งาน</p>
        )}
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
          {/* A required change cannot be skipped, only left by signing out. */}
          {user?.mustChangePassword ? (
            <button type="button" className={secondaryButton} onClick={() => void logout()}>
              ออกจากระบบ
            </button>
          ) : (
            <button type="button" className={secondaryButton} onClick={() => navigate(home)}>
              ยกเลิก
            </button>
          )}
        </div>
      </form>
    </div>
  )
}
