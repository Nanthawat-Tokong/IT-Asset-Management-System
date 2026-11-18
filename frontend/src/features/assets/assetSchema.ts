import { z } from 'zod'
import type { AssetDetailDto, AssetEditableFields, CreateAssetRequest, UpdateAssetRequest } from '../../types/api'
import { emptyToNull, optionalDate } from '../masterdata/schemas'

const text = (max: number) => z.string().trim().max(max, `ต้องไม่เกิน ${max} ตัวอักษร`)

const fields = z.object({
  categoryId: z.string().min(1, 'กรุณาเลือกประเภท'),
  brand: text(100).min(1, 'กรุณากรอกยี่ห้อ'),
  model: text(100).min(1, 'กรุณากรอกรุ่น'),
  spec: text(2000),
  serialNumber: text(100),
  govAssetNo: text(50),
  purchaseDate: optionalDate,
  purchasePrice: z
    .string()
    .trim()
    .regex(/^$|^[0-9]{1,12}(\.[0-9]{1,2})?$/, 'ราคาต้องเป็นตัวเลข ทศนิยมไม่เกิน 2 ตำแหน่ง'),
  vendorId: z.string(),
  contractId: z.string(),
  warrantyStart: optionalDate,
  warrantyEnd: optionalDate,
  licenseKey: text(500),
  licenseExpiry: optionalDate,
  locationId: z.string(),
  departmentId: z.string(),
  holderUserId: z.string(),
  status: z.enum(['IN_USE', 'SPARE']),
  nextMaintenanceDate: optionalDate,
  qrRaw: z.string().max(4000, 'ข้อความจาก QR ยาวเกินไป'),
  notes: text(2000),
  rowVersion: z.number().optional(),
})

export type AssetFormValues = z.infer<typeof fields>
export type AssetFormMode = 'create' | 'edit'

/** Location, status and holder are set only when creating; later they change through actions. */
export function createAssetSchema(mode: AssetFormMode) {
  const shape = mode === 'create' ? fields.extend({ locationId: z.string().min(1, 'กรุณาเลือกสถานที่') }) : fields

  return shape.superRefine((values, context) => {
    if (values.warrantyStart && values.warrantyEnd && values.warrantyEnd < values.warrantyStart) {
      context.addIssue({ code: 'custom', path: ['warrantyEnd'], message: 'วันสิ้นสุดประกันต้องไม่ก่อนวันเริ่มประกัน' })
    }
    if (mode === 'create' && values.status === 'SPARE' && values.holderUserId) {
      context.addIssue({ code: 'custom', path: ['holderUserId'], message: 'ทรัพย์สินสำรองต้องไม่มีผู้ถือ' })
    }
  })
}

export const emptyAssetValues: AssetFormValues = {
  categoryId: '',
  brand: '',
  model: '',
  spec: '',
  serialNumber: '',
  govAssetNo: '',
  purchaseDate: '',
  purchasePrice: '',
  vendorId: '',
  contractId: '',
  warrantyStart: '',
  warrantyEnd: '',
  licenseKey: '',
  licenseExpiry: '',
  locationId: '',
  departmentId: '',
  holderUserId: '',
  status: 'SPARE',
  nextMaintenanceDate: '',
  qrRaw: '',
  notes: '',
}

export function toFormValues(asset: AssetDetailDto): AssetFormValues {
  return {
    ...emptyAssetValues,
    categoryId: asset.categoryId,
    brand: asset.brand,
    model: asset.model,
    spec: asset.spec ?? '',
    serialNumber: asset.serialNumber ?? '',
    govAssetNo: asset.govAssetNo ?? '',
    purchaseDate: asset.purchaseDate ?? '',
    purchasePrice: asset.purchasePrice === null ? '' : String(asset.purchasePrice),
    vendorId: asset.vendorId ?? '',
    contractId: asset.contractId ?? '',
    warrantyStart: asset.warrantyStart ?? '',
    warrantyEnd: asset.warrantyEnd ?? '',
    licenseExpiry: asset.licenseExpiry ?? '',
    locationId: asset.locationId,
    nextMaintenanceDate: asset.nextMaintenanceDate ?? '',
    qrRaw: asset.qrRaw ?? '',
    notes: asset.notes ?? '',
    rowVersion: asset.rowVersion,
  }
}

function toEditableFields(values: AssetFormValues): AssetEditableFields {
  return {
    categoryId: values.categoryId,
    brand: values.brand,
    model: values.model,
    spec: emptyToNull(values.spec),
    serialNumber: emptyToNull(values.serialNumber),
    govAssetNo: emptyToNull(values.govAssetNo),
    purchaseDate: emptyToNull(values.purchaseDate),
    purchasePrice: values.purchasePrice === '' ? null : Number(values.purchasePrice),
    vendorId: emptyToNull(values.vendorId),
    contractId: emptyToNull(values.contractId),
    warrantyStart: emptyToNull(values.warrantyStart),
    warrantyEnd: emptyToNull(values.warrantyEnd),
    licenseExpiry: emptyToNull(values.licenseExpiry),
    nextMaintenanceDate: emptyToNull(values.nextMaintenanceDate),
    qrRaw: emptyToNull(values.qrRaw),
    notes: emptyToNull(values.notes),
  }
}

/**
 * @param scannedTextWithKey The original QR text when it holds a license key. The form itself only has
 * the masked text, so this is how the key reaches the server to be encrypted.
 */
export function toCreateRequest(values: AssetFormValues, scannedTextWithKey?: string | null): CreateAssetRequest {
  return {
    ...toEditableFields(values),
    qrRaw: scannedTextWithKey ?? emptyToNull(values.qrRaw),
    licenseKey: emptyToNull(values.licenseKey),
    locationId: values.locationId,
    departmentId: emptyToNull(values.departmentId),
    holderUserId: emptyToNull(values.holderUserId),
    status: values.status,
  }
}

/** Sends the version these values were loaded from, so a newer change by someone else causes a conflict. */
export function toUpdateRequest(values: AssetFormValues): UpdateAssetRequest {
  if (values.rowVersion === undefined) throw new Error('An edit form always holds the version it loaded.')
  return { ...toEditableFields(values), rowVersion: values.rowVersion }
}
