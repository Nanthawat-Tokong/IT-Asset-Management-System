import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { Field } from '../../components/Field'
import { FormActions } from '../../components/FormActions'
import { inputClass } from '../../components/styles'
import { submitWithErrors } from '../../lib/forms'
import { categoryKindLabel } from '../../lib/labels'
import type { CategoryDto, SaveCategoryRequest } from '../../types/api'
import { ActiveBadge, CrudTablePage, type CrudFormProps } from './CrudTablePage'
import { categoryHooks } from './hooks'
import { categorySchema, emptyToNull, numberOrNull, type CategoryValues } from './schemas'

function CategoryForm({ initial, onSubmit, onCancel }: CrudFormProps<CategoryDto, SaveCategoryRequest>) {
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<CategoryValues>({
    resolver: zodResolver(categorySchema),
    defaultValues: {
      code: initial?.code ?? '',
      name: initial?.name ?? '',
      kind: initial?.kind ?? 'HARDWARE',
      govCodePrefix: initial?.govCodePrefix ?? '',
      usefulLifeYears: initial?.usefulLifeYears ?? 3,
      maintenanceIntervalMonths: initial?.maintenanceIntervalMonths ?? null,
      isActive: initial?.isActive ?? true,
    },
  })

  const submit = handleSubmit((values) =>
    submitWithErrors(setError, () => onSubmit({ ...values, govCodePrefix: emptyToNull(values.govCodePrefix) })),
  )

  return (
    <form noValidate className="space-y-4" onSubmit={submit}>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="รหัส" required error={errors.code?.message}>
          <input className={inputClass} autoFocus {...register('code')} />
        </Field>
        <Field label="ชนิด" required error={errors.kind?.message}>
          <select className={inputClass} {...register('kind')}>
            {Object.entries(categoryKindLabel).map(([value, label]) => (
              <option key={value} value={value}>
                {label}
              </option>
            ))}
          </select>
        </Field>
      </div>
      <Field label="ชื่อ" required error={errors.name?.message}>
        <input className={inputClass} {...register('name')} />
      </Field>
      <Field label="รหัสนำหน้าเลขครุภัณฑ์" error={errors.govCodePrefix?.message} hint="เช่น 7440-001">
        <input className={inputClass} {...register('govCodePrefix')} />
      </Field>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="อายุการใช้งาน (ปี)" required error={errors.usefulLifeYears?.message}>
          <input className={inputClass} type="number" min={1} max={50} {...register('usefulLifeYears', { valueAsNumber: true })} />
        </Field>
        <Field label="รอบบำรุงรักษา (เดือน)" error={errors.maintenanceIntervalMonths?.message}>
          <input
            className={inputClass}
            type="number"
            min={1}
            max={120}
            {...register('maintenanceIntervalMonths', { setValueAs: numberOrNull })}
          />
        </Field>
      </div>
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" {...register('isActive')} />
        เปิดใช้งาน
      </label>
      <FormActions busy={isSubmitting} onCancel={onCancel} />
    </form>
  )
}

export function CategoriesPage() {
  return (
    <CrudTablePage<CategoryDto, SaveCategoryRequest>
      title="ประเภททรัพย์สิน"
      hooks={categoryHooks}
      showInactiveToggle
      columns={[
        { header: 'รหัส', cell: (row) => row.code },
        { header: 'ชื่อ', cell: (row) => row.name },
        { header: 'ชนิด', cell: (row) => categoryKindLabel[row.kind] },
        { header: 'รหัสครุภัณฑ์', cell: (row) => row.govCodePrefix ?? '-' },
        { header: 'อายุ (ปี)', cell: (row) => row.usefulLifeYears },
        { header: 'บำรุงรักษา (เดือน)', cell: (row) => row.maintenanceIntervalMonths ?? '-' },
        { header: 'สถานะ', cell: (row) => <ActiveBadge isActive={row.isActive} /> },
      ]}
      renderForm={(props) => <CategoryForm {...props} />}
    />
  )
}
