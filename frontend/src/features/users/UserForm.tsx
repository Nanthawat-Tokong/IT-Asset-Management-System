import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { z } from 'zod'
import { useAuth } from '../../auth/useAuth'
import { ControlledSelect } from '../../components/ControlledSelect'
import { Field } from '../../components/Field'
import { FormActions } from '../../components/FormActions'
import { inputClass } from '../../components/styles'
import { submitWithErrors } from '../../lib/forms'
import { roleLabel } from '../../lib/labels'
import type { CreateUserRequest, UpdateUserRequest, UserDto } from '../../types/api'
import { ALL_OPTIONS, departmentHooks } from '../masterdata/hooks'
import { emptyToNull } from '../masterdata/schemas'

const profile = {
  fullName: z.string().trim().min(1, 'กรุณากรอกชื่อ-นามสกุล').max(200, 'ต้องไม่เกิน 200 ตัวอักษร'),
  email: z.union([z.literal(''), z.email('รูปแบบอีเมลไม่ถูกต้อง').max(200, 'ต้องไม่เกิน 200 ตัวอักษร')]),
  role: z.enum(['ADMIN', 'STAFF', 'USER']),
  departmentId: z.string(),
}

const createSchema = z.object({
  ...profile,
  username: z
    .string()
    .trim()
    .toLowerCase()
    .min(3, 'ชื่อผู้ใช้ต้องมี 3-50 ตัวอักษร')
    .max(50, 'ชื่อผู้ใช้ต้องมี 3-50 ตัวอักษร')
    .regex(/^[a-z0-9._-]+$/, 'ชื่อผู้ใช้ใช้ได้เฉพาะ a-z, 0-9, จุด, ขีดกลาง และขีดล่าง'),
  initialPassword: z.string().min(8, 'รหัสผ่านต้องมีอย่างน้อย 8 ตัวอักษร'),
})

const updateSchema = z.object({ ...profile, isActive: z.boolean() })

type CreateValues = z.infer<typeof createSchema>
type UpdateValues = z.infer<typeof updateSchema>

/** Active departments, plus the user's current one even if it was deactivated later. */
function useDepartmentOptions(currentId?: string | null) {
  const departments = departmentHooks.useList({ ...ALL_OPTIONS, includeInactive: true })
  return (
    <>
      <option value="">ไม่ระบุ</option>
      {departments.data?.items
        .filter((department) => department.isActive || department.id === currentId)
        .map((department) => (
          <option key={department.id} value={department.id}>
            {department.name}
          </option>
        ))}
    </>
  )
}

function RoleOptions() {
  return Object.entries(roleLabel).map(([value, label]) => (
    <option key={value} value={value}>
      {label}
    </option>
  ))
}

interface CreateUserFormProps {
  onSubmit(body: CreateUserRequest): Promise<void>
  onCancel(): void
}

export function CreateUserForm({ onSubmit, onCancel }: CreateUserFormProps) {
  const departmentOptions = useDepartmentOptions()
  const {
    register,
    control,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<CreateValues>({
    resolver: zodResolver(createSchema),
    defaultValues: { username: '', fullName: '', email: '', role: 'USER', departmentId: '', initialPassword: '' },
  })

  const submit = handleSubmit((values) =>
    submitWithErrors(setError, () =>
      onSubmit({ ...values, email: emptyToNull(values.email), departmentId: emptyToNull(values.departmentId) }),
    ),
  )

  return (
    <form noValidate className="space-y-4" onSubmit={submit}>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="ชื่อผู้ใช้" required error={errors.username?.message}>
          <input className={inputClass} autoComplete="off" autoFocus {...register('username')} />
        </Field>
        <Field label="รหัสผ่านเริ่มต้น" required error={errors.initialPassword?.message} hint="ผู้ใช้ต้องเปลี่ยนเมื่อเข้าสู่ระบบครั้งแรก">
          <input className={inputClass} type="password" autoComplete="new-password" {...register('initialPassword')} />
        </Field>
      </div>
      <Field label="ชื่อ-นามสกุล" required error={errors.fullName?.message}>
        <input className={inputClass} {...register('fullName')} />
      </Field>
      <Field label="อีเมล" error={errors.email?.message}>
        <input className={inputClass} type="email" {...register('email')} />
      </Field>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="บทบาท" required error={errors.role?.message}>
          <select className={inputClass} {...register('role')}>
            <RoleOptions />
          </select>
        </Field>
        <Field label="หน่วยงาน" error={errors.departmentId?.message}>
          <ControlledSelect control={control} name="departmentId">
            {departmentOptions}
          </ControlledSelect>
        </Field>
      </div>
      <FormActions busy={isSubmitting} onCancel={onCancel} />
    </form>
  )
}

interface EditUserFormProps {
  initial: UserDto
  onSubmit(body: UpdateUserRequest): Promise<void>
  onCancel(): void
}

export function EditUserForm({ initial, onSubmit, onCancel }: EditUserFormProps) {
  const { user } = useAuth()
  const isSelf = user?.id === initial.id
  const departmentOptions = useDepartmentOptions(initial.departmentId)
  const {
    register,
    control,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<UpdateValues>({
    resolver: zodResolver(updateSchema),
    defaultValues: {
      fullName: initial.fullName,
      email: initial.email ?? '',
      role: initial.role,
      departmentId: initial.departmentId ?? '',
      isActive: initial.isActive,
    },
  })

  const submit = handleSubmit((values) =>
    submitWithErrors(setError, () =>
      onSubmit({ ...values, email: emptyToNull(values.email), departmentId: emptyToNull(values.departmentId) }),
    ),
  )

  return (
    <form noValidate className="space-y-4" onSubmit={submit}>
      <p className="text-sm text-slate-600">ชื่อผู้ใช้: {initial.username}</p>
      <Field label="ชื่อ-นามสกุล" required error={errors.fullName?.message}>
        <input className={inputClass} autoFocus {...register('fullName')} />
      </Field>
      <Field label="อีเมล" error={errors.email?.message}>
        <input className={inputClass} type="email" {...register('email')} />
      </Field>
      <div className="grid gap-4 sm:grid-cols-2">
        {isSelf ? (
          <div>
            <p className="mb-1 text-sm font-semibold text-slate-700">สิทธิ์ของบัญชี</p>
            <p className="py-2 text-sm">{roleLabel[initial.role]}</p>
            <p className="text-xs text-slate-500">ไม่สามารถเปลี่ยนบทบาทหรือปิดใช้งานบัญชีของตนเองได้</p>
          </div>
        ) : (
          <Field label="บทบาท" required error={errors.role?.message}>
            <select className={inputClass} {...register('role')}>
              <RoleOptions />
            </select>
          </Field>
        )}
        <Field label="หน่วยงาน" error={errors.departmentId?.message}>
          <ControlledSelect control={control} name="departmentId">
            {departmentOptions}
          </ControlledSelect>
        </Field>
      </div>
      {!isSelf && (
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" {...register('isActive')} />
          เปิดใช้งาน
        </label>
      )}
      <FormActions busy={isSubmitting} onCancel={onCancel} />
    </form>
  )
}
