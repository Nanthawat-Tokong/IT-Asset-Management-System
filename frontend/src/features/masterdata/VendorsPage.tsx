import { zodResolver } from '@hookform/resolvers/zod'
import { useForm } from 'react-hook-form'
import { Field } from '../../components/Field'
import { FormActions } from '../../components/FormActions'
import { inputClass } from '../../components/styles'
import { submitWithErrors } from '../../lib/forms'
import type { SaveVendorRequest, VendorDto } from '../../types/api'
import { CrudTablePage, type CrudFormProps } from './CrudTablePage'
import { vendorHooks } from './hooks'
import { emptyToNull, vendorSchema, type VendorValues } from './schemas'

function VendorForm({ initial, onSubmit, onCancel }: CrudFormProps<VendorDto, SaveVendorRequest>) {
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<VendorValues>({
    resolver: zodResolver(vendorSchema),
    defaultValues: {
      name: initial?.name ?? '',
      vendorCode: initial?.vendorCode ?? '',
      serviceDeskPhone: initial?.serviceDeskPhone ?? '',
      email: initial?.email ?? '',
      contactNote: initial?.contactNote ?? '',
    },
  })

  const submit = handleSubmit((values) =>
    submitWithErrors(setError, () =>
      onSubmit({
        name: values.name,
        vendorCode: emptyToNull(values.vendorCode),
        serviceDeskPhone: emptyToNull(values.serviceDeskPhone),
        email: emptyToNull(values.email),
        contactNote: emptyToNull(values.contactNote),
      }),
    ),
  )

  return (
    <form noValidate className="space-y-4" onSubmit={submit}>
      <Field label="ชื่อผู้ขาย" required error={errors.name?.message}>
        <input className={inputClass} autoFocus {...register('name')} />
      </Field>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="รหัสผู้ขาย" error={errors.vendorCode?.message}>
          <input className={inputClass} {...register('vendorCode')} />
        </Field>
        <Field label="เบอร์ Service Desk" error={errors.serviceDeskPhone?.message}>
          <input className={inputClass} {...register('serviceDeskPhone')} />
        </Field>
      </div>
      <Field label="อีเมล" error={errors.email?.message}>
        <input className={inputClass} type="email" {...register('email')} />
      </Field>
      <Field label="หมายเหตุการติดต่อ" error={errors.contactNote?.message}>
        <textarea className={inputClass} rows={3} {...register('contactNote')} />
      </Field>
      <FormActions busy={isSubmitting} onCancel={onCancel} />
    </form>
  )
}

export function VendorsPage() {
  return (
    <CrudTablePage<VendorDto, SaveVendorRequest>
      title="ผู้ขาย"
      hooks={vendorHooks}
      columns={[
        { header: 'ชื่อผู้ขาย', cell: (row) => row.name },
        { header: 'รหัสผู้ขาย', cell: (row) => row.vendorCode ?? '-' },
        { header: 'Service Desk', cell: (row) => row.serviceDeskPhone ?? '-' },
        { header: 'อีเมล', cell: (row) => row.email ?? '-' },
      ]}
      renderForm={(props) => <VendorForm {...props} />}
    />
  )
}
