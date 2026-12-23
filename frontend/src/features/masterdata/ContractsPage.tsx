import { zodResolver } from '@hookform/resolvers/zod'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { ControlledSelect } from '../../components/ControlledSelect'
import { Field } from '../../components/Field'
import { FormActions } from '../../components/FormActions'
import { inputClass } from '../../components/styles'
import { formatThaiDate } from '../../lib/dates'
import { submitWithErrors } from '../../lib/forms'
import { AttachmentsPanel } from '../attachments/AttachmentsPanel'
import type { ContractDto, SaveContractRequest } from '../../types/api'
import { CrudTablePage, type CrudFormProps } from './CrudTablePage'
import { ALL_OPTIONS, contractHooks, vendorHooks } from './hooks'
import { contractSchema, emptyToNull, type ContractValues } from './schemas'

function ContractForm({ initial, onSubmit, onCancel }: CrudFormProps<ContractDto, SaveContractRequest>) {
  const vendors = vendorHooks.useList(ALL_OPTIONS)
  const {
    register,
    control,
    handleSubmit,
    setError,
    formState: { errors, isSubmitting },
  } = useForm<ContractValues>({
    resolver: zodResolver(contractSchema),
    defaultValues: {
      contractNo: initial?.contractNo ?? '',
      vendorId: initial?.vendorId ?? '',
      startDate: initial?.startDate ?? '',
      endDate: initial?.endDate ?? '',
      description: initial?.description ?? '',
    },
  })

  const submit = handleSubmit((values) =>
    submitWithErrors(setError, () => onSubmit({ ...values, description: emptyToNull(values.description) })),
  )

  return (
    <form noValidate className="space-y-4" onSubmit={submit}>
      <Field label="เลขที่สัญญา" required error={errors.contractNo?.message}>
        <input className={inputClass} autoFocus {...register('contractNo')} />
      </Field>
      <Field label="ผู้ขาย" required error={errors.vendorId?.message}>
        <ControlledSelect control={control} name="vendorId">
          <option value="">เลือกผู้ขาย</option>
          {vendors.data?.items.map((vendor) => (
            <option key={vendor.id} value={vendor.id}>
              {vendor.name}
            </option>
          ))}
        </ControlledSelect>
      </Field>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="วันเริ่ม" required error={errors.startDate?.message}>
          <input className={inputClass} type="date" {...register('startDate')} />
        </Field>
        <Field label="วันสิ้นสุด" required error={errors.endDate?.message}>
          <input className={inputClass} type="date" {...register('endDate')} />
        </Field>
      </div>
      <Field label="รายละเอียด" error={errors.description?.message}>
        <textarea className={inputClass} rows={3} {...register('description')} />
      </Field>
      <FormActions busy={isSubmitting} onCancel={onCancel} />
    </form>
  )
}

/** The form, then the contract's files: they are saved straight away, apart from the form's บันทึก. */
function ContractEditor(props: CrudFormProps<ContractDto, SaveContractRequest>) {
  return (
    <div className="space-y-6">
      <ContractForm {...props} />
      {props.initial ? (
        <AttachmentsPanel contractId={props.initial.id} />
      ) : (
        <p className="rounded-lg bg-gray-100 px-4 py-3 text-sm text-gray-600">
          ไฟล์สัญญา: บันทึกสัญญาก่อน แล้วกด "แก้ไข" เพื่อแนบไฟล์สัญญา (PDF หรือรูปภาพ)
        </p>
      )}
    </div>
  )
}

export function ContractsPage() {
  const [vendorId, setVendorId] = useState('')
  const vendors = vendorHooks.useList(ALL_OPTIONS)

  return (
    <CrudTablePage<ContractDto, SaveContractRequest>
      title="สัญญา"
      hooks={contractHooks}
      extraParams={{ vendorId }}
      extraFilters={
        <select
          aria-label="กรองตามผู้ขาย"
          className={`${inputClass} sm:w-64`}
          value={vendorId}
          onChange={(event) => setVendorId(event.target.value)}
        >
          <option value="">ผู้ขายทั้งหมด</option>
          {vendors.data?.items.map((vendor) => (
            <option key={vendor.id} value={vendor.id}>
              {vendor.name}
            </option>
          ))}
        </select>
      }
      columns={[
        { header: 'เลขที่สัญญา', cell: (row) => row.contractNo },
        { header: 'ผู้ขาย', cell: (row) => row.vendorName },
        { header: 'วันเริ่ม', cell: (row) => formatThaiDate(row.startDate) },
        { header: 'วันสิ้นสุด', cell: (row) => formatThaiDate(row.endDate) },
      ]}
      renderForm={(props) => <ContractEditor {...props} />}
    />
  )
}
