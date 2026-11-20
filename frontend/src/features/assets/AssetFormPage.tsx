import { zodResolver } from '@hookform/resolvers/zod'
import { useMemo, useRef, useState, type BaseSyntheticEvent, type ReactNode } from 'react'
import { Controller, useForm, useWatch, type Control } from 'react-hook-form'
import { Link, useNavigate, useParams } from 'react-router'
import { toast } from 'sonner'
import { ControlledSelect } from '../../components/ControlledSelect'
import { Field } from '../../components/Field'
import { FormActions } from '../../components/FormActions'
import { NotFoundPage } from '../../components/NotFoundPage'
import { PageHeader } from '../../components/PageHeader'
import { QrScanDialog } from '../../components/QrScanDialog'
import { Spinner } from '../../components/Spinner'
import { inputClass, linkButton, secondaryButton } from '../../components/styles'
import { ApiError } from '../../lib/api'
import { applyServerErrors, errorMessage } from '../../lib/forms'
import { assetStatusLabel } from '../../lib/labels'
import type { AssetDetailDto, QrParseResult } from '../../types/api'
import {
  ALL_OPTIONS,
  categoryHooks,
  contractHooks,
  departmentHooks,
  locationHooks,
  vendorHooks,
} from '../masterdata/hooks'
import { useAsset, useCreateAsset, useNextGovAssetNo, useParseQr, useUpdateAsset } from './api'
import { applyQrResult, type QrNotice } from './applyQrResult'
import {
  createAssetSchema,
  emptyAssetValues,
  toCreateRequest,
  toFormValues,
  toUpdateRequest,
  type AssetFormValues,
} from './assetSchema'
import { QrNotices } from './QrNotices'
import { UserPicker } from './UserPicker'

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="rounded-lg border border-slate-200 bg-white p-4">
      <h2 className="mb-3 font-semibold">{title}</h2>
      <div className="grid gap-4 sm:grid-cols-2">{children}</div>
    </section>
  )
}

/** Takes the id from Field, which links the label to the search box. */
function HolderPicker({ control, id }: { control: Control<AssetFormValues>; id?: string }) {
  return (
    <Controller
      control={control}
      name="holderUserId"
      render={({ field }) => <UserPicker id={id} value={field.value} onChange={field.onChange} />}
    />
  )
}

export function AssetFormPage() {
  const { id } = useParams()
  const asset = useAsset(id)
  const [formVersion, setFormVersion] = useState(0)

  if (id && asset.isLoading) return <Spinner />
  if (id && asset.error instanceof ApiError && asset.error.status === 404) {
    return <NotFoundPage message="ไม่พบทรัพย์สิน" />
  }
  if (id && !asset.data) {
    return (
      <p role="alert" className="text-sm text-red-700">
        {errorMessage(asset.error)}
      </p>
    )
  }
  if (asset.data?.status === 'DISPOSED') {
    return <NotFoundPage message="ทรัพย์สินถูกจำหน่ายแล้ว ไม่สามารถแก้ไขได้" />
  }

  return (
    <AssetForm
      key={`${id ?? 'new'}:${formVersion}`}
      asset={asset.data}
      onReload={async () => {
        await asset.refetch()
        setFormVersion((version) => version + 1)
      }}
    />
  )
}

interface AssetFormProps {
  asset?: AssetDetailDto
  onReload(): Promise<void>
}

function AssetForm({ asset, onReload }: AssetFormProps) {
  const navigate = useNavigate()
  const mode = asset ? 'edit' : 'create'
  const schema = useMemo(() => createAssetSchema(mode), [mode])
  const {
    register,
    control,
    handleSubmit,
    setError,
    setValue,
    getValues,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<AssetFormValues>({
    resolver: zodResolver(schema),
    defaultValues: asset ? toFormValues(asset) : emptyAssetValues,
  })

  // Inactive records stay listed so an existing asset keeps showing its current value.
  const allRecords = { ...ALL_OPTIONS, includeInactive: true }
  const categories = categoryHooks.useList(allRecords).data?.items ?? []
  const locations = locationHooks.useList(allRecords).data?.items ?? []
  const departments = departmentHooks.useList(ALL_OPTIONS).data?.items ?? []
  const vendors = vendorHooks.useList(ALL_OPTIONS).data?.items ?? []
  const contracts = contractHooks.useList(ALL_OPTIONS).data?.items ?? []

  const createAsset = useCreateAsset()
  const updateAsset = useUpdateAsset()
  const parseQr = useParseQr()
  const nextGovAssetNo = useNextGovAssetNo()
  const createVendor = vendorHooks.useCreate()
  const createContract = contractHooks.useCreate()

  const [scanning, setScanning] = useState(false)
  const [qr, setQr] = useState<{ parsed: QrParseResult; notices: QrNotice[] } | null>(null)
  // Held outside the form state: it may contain a license key, which is only sent when creating.
  const scannedTextWithKey = useRef<string | null>(null)

  // useWatch, not watch(): the React Compiler cannot memoise a component that calls watch().
  const [categoryId, vendorId, status, qrRaw] = useWatch({ control, name: ['categoryId', 'vendorId', 'status', 'qrRaw'] })
  const isSoftware = categories.find((category) => category.id === categoryId)?.kind === 'SOFTWARE'
  const visibleContracts = vendorId ? contracts.filter((contract) => contract.vendorId === vendorId) : contracts

  function dismissNotice(kind: QrNotice['kind']) {
    setQr((current) => current && { ...current, notices: current.notices.filter((notice) => notice.kind !== kind) })
  }

  async function handleQrText(text: string) {
    setScanning(false)
    try {
      const response = await parseQr.mutateAsync(text)
      const { values, notices } = applyQrResult(response, getValues(), mode)
      scannedTextWithKey.current = mode === 'create' && response.parsed.hasLicenseKey ? text : null
      reset(values, { keepDefaultValues: true })
      setQr({ parsed: response.parsed, notices })
    } catch (error) {
      toast.error(errorMessage(error))
    }
  }

  async function handleCreateVendor() {
    if (!qr) return
    try {
      const vendor = await createVendor.mutateAsync({
        name: qr.parsed.vendorName ?? qr.parsed.vendorCode ?? '',
        vendorCode: qr.parsed.vendorCode,
        serviceDeskPhone: qr.parsed.serviceDeskPhone,
        email: null,
        contactNote: null,
      })
      setValue('vendorId', vendor.id, { shouldDirty: true })
      dismissNotice('vendor-missing')
    } catch (error) {
      toast.error(errorMessage(error))
    }
  }

  async function handleCreateContract() {
    const { contractNo, warrantyStart, warrantyEnd } = qr?.parsed ?? {}
    if (!contractNo || !warrantyStart || !warrantyEnd || !vendorId) return
    try {
      const contract = await createContract.mutateAsync({
        contractNo,
        vendorId,
        startDate: warrantyStart,
        endDate: warrantyEnd,
        description: null,
      })
      setValue('contractId', contract.id, { shouldDirty: true })
      dismissNotice('contract-missing')
    } catch (error) {
      toast.error(errorMessage(error))
    }
  }

  async function handleProposeGovAssetNo() {
    if (!categoryId) {
      toast.error('กรุณาเลือกประเภทก่อน')
      return
    }
    try {
      const { proposal } = await nextGovAssetNo.mutateAsync({
        categoryId,
        purchaseDate: getValues('purchaseDate') || undefined,
      })
      if (proposal) setValue('govAssetNo', proposal, { shouldDirty: true })
      else toast.error('ประเภทนี้ไม่มีรหัสนำหน้าเลขครุภัณฑ์')
    } catch (error) {
      if (!applyServerErrors(setError, error)) toast.error(errorMessage(error))
    }
  }

  // Built when the form is submitted, not during render: the handler reads scannedTextWithKey (a ref).
  const submit = (event?: BaseSyntheticEvent) => handleSubmit(save)(event)

  async function save(values: AssetFormValues) {
    try {
      const saved = asset
        ? await updateAsset.mutateAsync({ id: asset.id, body: toUpdateRequest(values) })
        : await createAsset.mutateAsync(toCreateRequest(values, scannedTextWithKey.current))
      toast.success('บันทึกแล้ว')
      navigate(`/assets/${saved.id}`)
    } catch (error) {
      if (applyServerErrors(setError, error)) return
      if (asset && error instanceof ApiError && error.status === 409) {
        toast.error(error.message, { action: { label: 'โหลดใหม่', onClick: () => void onReload() } })
      } else {
        toast.error(errorMessage(error))
      }
    }
  }

  const creatingFromQr = createVendor.isPending || createContract.isPending

  return (
    <>
      <PageHeader
        title={asset ? `แก้ไขทรัพย์สิน ${asset.assetCode}` : 'เพิ่มทรัพย์สิน'}
        actions={
          <button type="button" className={secondaryButton} disabled={parseQr.isPending} onClick={() => setScanning(true)}>
            สแกน QR
          </button>
        }
      />

      {qr && (
        <QrNotices
          notices={qr.notices}
          parsed={qr.parsed}
          vendorId={vendorId}
          busy={creatingFromQr}
          onCreateVendor={() => void handleCreateVendor()}
          onCreateContract={() => void handleCreateContract()}
        />
      )}

      <form noValidate className="space-y-4" onSubmit={submit}>
        <Section title="ข้อมูลทั่วไป">
          <Field label="ประเภท" required error={errors.categoryId?.message}>
            <ControlledSelect control={control} name="categoryId">
              <option value="">เลือกประเภท</option>
              {categories
                .filter((category) => category.isActive || category.id === asset?.categoryId)
                .map((category) => (
                  <option key={category.id} value={category.id}>
                    {category.name}
                  </option>
                ))}
            </ControlledSelect>
          </Field>
          <Field
            label="เลขครุภัณฑ์"
            error={errors.govAssetNo?.message}
            hint={
              <button type="button" className={linkButton} disabled={nextGovAssetNo.isPending} onClick={() => void handleProposeGovAssetNo()}>
                เสนอเลขอัตโนมัติ
              </button>
            }
          >
            <input className={inputClass} {...register('govAssetNo')} />
          </Field>
          <Field label="ยี่ห้อ" required error={errors.brand?.message}>
            <input className={inputClass} {...register('brand')} />
          </Field>
          <Field label="รุ่น" required error={errors.model?.message}>
            <input className={inputClass} {...register('model')} />
          </Field>
          <Field label="Serial Number" error={errors.serialNumber?.message}>
            <input className={inputClass} {...register('serialNumber')} />
          </Field>
          <Field label="วันบำรุงรักษาครั้งถัดไป" error={errors.nextMaintenanceDate?.message}>
            <input className={inputClass} type="date" {...register('nextMaintenanceDate')} />
          </Field>
          <div className="sm:col-span-2">
            <Field label="รายละเอียด" error={errors.spec?.message}>
              <textarea className={inputClass} rows={3} {...register('spec')} />
            </Field>
          </div>
        </Section>

        <Section title="การจัดซื้อและสัญญา">
          <Field label="วันที่จัดซื้อ" error={errors.purchaseDate?.message}>
            <input className={inputClass} type="date" {...register('purchaseDate')} />
          </Field>
          <Field label="ราคาจัดซื้อ (บาท)" error={errors.purchasePrice?.message}>
            <input className={inputClass} inputMode="decimal" {...register('purchasePrice')} />
          </Field>
          <Field label="ผู้ขาย" error={errors.vendorId?.message}>
            <ControlledSelect
              control={control}
              name="vendorId"
              onValueChange={(value) => {
                const contract = contracts.find((item) => item.id === getValues('contractId'))
                if (contract && value && contract.vendorId !== value) setValue('contractId', '', { shouldDirty: true })
              }}
            >
              <option value="">ไม่ระบุ</option>
              {vendors.map((vendor) => (
                <option key={vendor.id} value={vendor.id}>
                  {vendor.name}
                </option>
              ))}
            </ControlledSelect>
          </Field>
          <Field label="สัญญา" error={errors.contractId?.message}>
            <ControlledSelect
              control={control}
              name="contractId"
              onValueChange={(value) => {
                const contract = contracts.find((item) => item.id === value)
                if (contract) setValue('vendorId', contract.vendorId, { shouldDirty: true })
              }}
            >
              <option value="">ไม่ระบุ</option>
              {visibleContracts.map((contract) => (
                <option key={contract.id} value={contract.id}>
                  {contract.contractNo}
                </option>
              ))}
            </ControlledSelect>
          </Field>
        </Section>

        <Section title="การรับประกัน">
          <Field label="วันเริ่มประกัน" error={errors.warrantyStart?.message}>
            <input className={inputClass} type="date" {...register('warrantyStart')} />
          </Field>
          <Field label="วันสิ้นสุดประกัน" error={errors.warrantyEnd?.message}>
            <input className={inputClass} type="date" {...register('warrantyEnd')} />
          </Field>
          {isSoftware && (
            <>
              {/* An existing key is changed on its own from the asset's detail page. */}
              {!asset && (
                <Field label="License Key" error={errors.licenseKey?.message}>
                  <input className={inputClass} type="password" autoComplete="new-password" {...register('licenseKey')} />
                </Field>
              )}
              <Field label="วันหมดอายุไลเซนส์" error={errors.licenseExpiry?.message}>
                <input className={inputClass} type="date" {...register('licenseExpiry')} />
              </Field>
            </>
          )}
        </Section>

        {!asset && (
          <Section title="ที่ตั้งและผู้ถือ">
            <Field label="สถานะ" required error={errors.status?.message}>
              <select
                className={inputClass}
                {...register('status', {
                  onChange: (event: { target: { value: string } }) => {
                    if (event.target.value === 'SPARE') setValue('holderUserId', '')
                  },
                })}
              >
                <option value="SPARE">{assetStatusLabel.SPARE}</option>
                <option value="IN_USE">{assetStatusLabel.IN_USE}</option>
              </select>
            </Field>
            <Field label="สถานที่" required error={errors.locationId?.message}>
              <ControlledSelect control={control} name="locationId">
                <option value="">เลือกสถานที่</option>
                {locations
                  .filter((location) => location.isActive)
                  .map((location) => (
                    <option key={location.id} value={location.id}>
                      {location.name}
                    </option>
                  ))}
              </ControlledSelect>
            </Field>
            <Field label="หน่วยงาน" error={errors.departmentId?.message}>
              <ControlledSelect control={control} name="departmentId">
                <option value="">ไม่ระบุ</option>
                {departments.map((department) => (
                  <option key={department.id} value={department.id}>
                    {department.name}
                  </option>
                ))}
              </ControlledSelect>
            </Field>
            {status === 'IN_USE' && (
              <Field label="ผู้ถือ" error={errors.holderUserId?.message}>
                <HolderPicker control={control} />
              </Field>
            )}
          </Section>
        )}

        <section className="rounded-lg border border-slate-200 bg-white p-4">
          <Field label="หมายเหตุ" error={errors.notes?.message}>
            <textarea className={inputClass} rows={3} {...register('notes')} />
          </Field>
          {qrRaw && (
            <details className="mt-3 text-sm">
              <summary className="cursor-pointer font-semibold text-slate-700">ข้อความดิบจาก QR</summary>
              <pre className="mt-2 max-h-48 overflow-auto whitespace-pre-wrap break-all rounded bg-slate-50 p-2 font-sans text-xs">{qrRaw}</pre>
            </details>
          )}
        </section>

        <FormActions busy={isSubmitting} onCancel={() => navigate(asset ? `/assets/${asset.id}` : '/assets')} />
      </form>

      <p className="mt-3 text-xs text-slate-500">
        <Link to="/assets" className="hover:underline">
          กลับไปรายการทรัพย์สิน
        </Link>
      </p>

      <QrScanDialog open={scanning} onClose={() => setScanning(false)} onResult={(text) => void handleQrText(text)} />
    </>
  )
}
