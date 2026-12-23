import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Navigate, useSearchParams } from 'react-router'
import { z } from 'zod'
import { useAuth } from '../../auth/useAuth'
import { Field } from '../../components/Field'
import { PasswordInput } from '../../components/PasswordInput'
import { Spinner } from '../../components/Spinner'
import { inputClass, primaryButton } from '../../components/styles'
import { Copyright } from '../../components/Copyright'
import { homePathFor } from '../../layout/nav'

const schema = z.object({
  username: z.string().trim().min(1, 'กรุณากรอกชื่อผู้ใช้'),
  password: z.string().min(1, 'กรุณากรอกรหัสผ่าน'),
})

type LoginValues = z.infer<typeof schema>

/** Only paths inside this app: "//host" and "/\host" would leave the site. */
function safeNext(next: string | null): string | null {
  return next && next.startsWith('/') && !next.startsWith('//') && !next.startsWith('/\\') ? next : null
}

export function LoginPage() {
  const { status, user, login } = useAuth()
  const [searchParams] = useSearchParams()
  const [serverError, setServerError] = useState<string | null>(null)
  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<LoginValues>({ resolver: zodResolver(schema) })

  if (status === 'loading') return <Spinner />
  if (status === 'authenticated' && user) {
    return <Navigate to={safeNext(searchParams.get('next')) ?? homePathFor(user.role)} replace />
  }

  const onSubmit = handleSubmit(async ({ username, password }) => {
    setServerError(null)
    try {
      await login(username, password)
    } catch (error) {
      setServerError(error instanceof Error ? error.message : 'ไม่สามารถเข้าสู่ระบบได้')
    }
  })

  return (
    <div className="flex min-h-screen flex-col items-center justify-center bg-slate-100 p-4 font-sans">
      <form onSubmit={onSubmit} noValidate className="w-full max-w-sm space-y-4 rounded-lg bg-surface p-6 shadow">
        <h1 className="text-center text-lg font-semibold">ระบบจัดการครุภัณฑ์ไอที</h1>
        {serverError && (
          <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
            {serverError}
          </p>
        )}
        <Field label="ชื่อผู้ใช้" error={errors.username?.message}>
          <input className={inputClass} autoComplete="username" autoFocus {...register('username')} />
        </Field>
        <Field label="รหัสผ่าน" error={errors.password?.message}>
          <PasswordInput autoComplete="current-password" {...register('password')} />
        </Field>
        <button type="submit" className={`${primaryButton} w-full`} disabled={isSubmitting}>
          เข้าสู่ระบบ
        </button>
      </form>
      <Copyright />
    </div>
  )
}
