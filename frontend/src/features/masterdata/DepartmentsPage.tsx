import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { Field } from '../../components/Field'
import { FormActions } from '../../components/FormActions'
import { inputClass } from '../../components/styles'
import { submitWithErrors } from '../../lib/forms'
import type { DepartmentDto, SaveDepartmentRequest } from '../../types/api'
import { ActiveBadge, CrudTablePage, type CrudFormProps } from './CrudTablePage'
import { departmentHooks } from './hooks'
import { departmentSchema, type DepartmentValues } from './schemas'

function DepartmentForm({ initial, onSubmit, onCancel }: CrudFormProps<DepartmentDto, SaveDepartmentRequest>) {
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<DepartmentValues>({
    resolver: zodResolver(departmentSchema),
    defaultValues: { code: initial?.code ?? '', name: initial?.name ?? '', isActive: initial?.isActive ?? true },
  })

  return (
    <form
      noValidate
      className="space-y-4"
      onSubmit={handleSubmit((values) => submitWithErrors(setError, () => onSubmit(values)))}
    >
      <Field label="รหัส" required error={errors.code?.message}>
        <input className={inputClass} autoFocus {...register('code')} />
      </Field>
      <Field label="ชื่อ" required error={errors.name?.message}>
        <input className={inputClass} {...register('name')} />
      </Field>
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" {...register('isActive')} />
        เปิดใช้งาน
      </label>
      <FormActions busy={isSubmitting} onCancel={onCancel} />
    </form>
  )
}

export function DepartmentsPage() {
  return (
    <CrudTablePage<DepartmentDto, SaveDepartmentRequest>
      title="หน่วยงาน"
      hooks={departmentHooks}
      showInactiveToggle
      columns={[
        { header: 'รหัส', cell: (row) => row.code },
        { header: 'ชื่อ', cell: (row) => row.name },
        { header: 'สถานะ', cell: (row) => <ActiveBadge isActive={row.isActive} /> },
      ]}
      renderForm={(props) => <DepartmentForm {...props} />}
    />
  )
}
