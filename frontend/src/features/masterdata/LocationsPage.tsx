import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { Field } from '../../components/Field'
import { FormActions } from '../../components/FormActions'
import { inputClass } from '../../components/styles'
import { submitWithErrors } from '../../lib/forms'
import type { LocationDto, SaveLocationRequest } from '../../types/api'
import { ActiveBadge, CrudTablePage, type CrudFormProps } from './CrudTablePage'
import { locationHooks } from './hooks'
import { emptyToNull, locationSchema, type LocationValues } from './schemas'

function LocationForm({ initial, onSubmit, onCancel }: CrudFormProps<LocationDto, SaveLocationRequest>) {
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<LocationValues>({
    resolver: zodResolver(locationSchema),
    defaultValues: {
      code: initial?.code ?? '',
      name: initial?.name ?? '',
      building: initial?.building ?? '',
      floor: initial?.floor ?? '',
      room: initial?.room ?? '',
      isActive: initial?.isActive ?? true,
    },
  })

  const submit = handleSubmit((values) =>
    submitWithErrors(setError, () =>
      onSubmit({
        ...values,
        building: emptyToNull(values.building),
        floor: emptyToNull(values.floor),
        room: emptyToNull(values.room),
      }),
    ),
  )

  return (
    <form noValidate className="space-y-4" onSubmit={submit}>
      <Field label="รหัส" required error={errors.code?.message}>
        <input className={inputClass} autoFocus {...register('code')} />
      </Field>
      <Field label="ชื่อ" required error={errors.name?.message}>
        <input className={inputClass} {...register('name')} />
      </Field>
      <div className="grid gap-4 sm:grid-cols-3">
        <Field label="อาคาร" error={errors.building?.message}>
          <input className={inputClass} {...register('building')} />
        </Field>
        <Field label="ชั้น" error={errors.floor?.message}>
          <input className={inputClass} {...register('floor')} />
        </Field>
        <Field label="ห้อง" error={errors.room?.message}>
          <input className={inputClass} {...register('room')} />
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

export function LocationsPage() {
  return (
    <CrudTablePage<LocationDto, SaveLocationRequest>
      title="สถานที่"
      hooks={locationHooks}
      showInactiveToggle
      columns={[
        { header: 'รหัส', cell: (row) => row.code },
        { header: 'ชื่อ', cell: (row) => row.name },
        { header: 'อาคาร', cell: (row) => row.building ?? '-' },
        { header: 'ชั้น', cell: (row) => row.floor ?? '-' },
        { header: 'ห้อง', cell: (row) => row.room ?? '-' },
        { header: 'สถานะ', cell: (row) => <ActiveBadge isActive={row.isActive} /> },
      ]}
      renderForm={(props) => <LocationForm {...props} />}
    />
  )
}
