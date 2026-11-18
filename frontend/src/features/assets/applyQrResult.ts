import type { ParseQrResponse } from '../../types/api'
import type { AssetFormValues } from './assetSchema'

export interface QrNotice {
  kind:
    | 'vendor-missing'
    | 'contract-missing'
    | 'department-missing'
    | 'existing-asset'
    | 'unrecognized'
    | 'warranty-unread'
    | 'license-found'
  text: string
  assetId?: string
  /** The scanned text with any license key masked, shown so staff can check it and fill the form by hand. */
  rawText?: string
}

export type QrFormMode = 'create' | 'edit'

const LICENSE_FOUND_TEXT: Record<QrFormMode, string> = {
  create: 'พบ License Key ใน QR ระบบจะเข้ารหัสเมื่อบันทึก และไม่แสดงค่าบนหน้าจอ',
  edit: 'พบ License Key ใน QR แต่ระบบไม่ได้เปลี่ยนค่าเดิม หากต้องการเปลี่ยนให้ทำที่หน้ารายละเอียด',
}

function appendSpec(spec: string, extras: string | null): string {
  if (!extras || spec.includes(extras)) return spec
  return spec ? `${spec}\n${extras}` : extras
}

function buildNotices(response: ParseQrResponse, mode: QrFormMode): QrNotice[] {
  const { parsed, existingAsset, vendorId, contractId, departmentId, redactedText: rawText } = response
  const notices: QrNotice[] = []

  if (existingAsset) {
    notices.push({
      kind: 'existing-asset',
      text: `QR นี้ตรงกับทรัพย์สิน ${existingAsset.assetCode} ที่มีอยู่แล้ว`,
      assetId: existingAsset.id,
    })
  } else if (parsed.systemAssetCode) {
    notices.push({ kind: 'unrecognized', text: `ไม่พบทรัพย์สินรหัส ${parsed.systemAssetCode} ในระบบ`, rawText })
  }

  const vendorLabel = parsed.vendorName ?? parsed.vendorCode
  if (vendorLabel && !vendorId) {
    notices.push({ kind: 'vendor-missing', text: `ไม่พบผู้ขาย "${vendorLabel}" ในระบบ` })
  }
  if (parsed.contractNo && !contractId) {
    notices.push({ kind: 'contract-missing', text: `ไม่พบสัญญา "${parsed.contractNo}" ในระบบ` })
  }
  if (parsed.departmentName && !departmentId) {
    notices.push({ kind: 'department-missing', text: `ไม่พบหน่วยงาน "${parsed.departmentName}" ในระบบ กรุณาเลือกเอง` })
  }
  if (parsed.unreadWarranty) {
    notices.push({
      kind: 'warranty-unread',
      text: `อ่านวันที่รับประกันจาก QR ไม่ได้ ("${parsed.unreadWarranty}") กรุณาตรวจสอบและกรอกเอง`,
    })
  }
  if (parsed.hasLicenseKey) {
    notices.push({ kind: 'license-found', text: LICENSE_FOUND_TEXT[mode] })
  }
  if (!parsed.isRecognized) {
    notices.push({ kind: 'unrecognized', text: 'อ่านข้อมูลจาก QR ไม่ได้ กรุณาตรวจสอบข้อความและกรอกข้อมูลเอง', rawText })
  }

  return notices
}

/** Fills only what the QR provided; everything else in the form stays as it is. */
export function applyQrResult(
  response: ParseQrResponse,
  current: AssetFormValues,
  mode: QrFormMode,
): { values: AssetFormValues; notices: QrNotice[] } {
  const { parsed } = response

  return {
    values: {
      ...current,
      serialNumber: parsed.serialNumber ?? current.serialNumber,
      brand: parsed.brand ?? current.brand,
      model: parsed.model ?? current.model,
      warrantyStart: parsed.warrantyStart ?? current.warrantyStart,
      warrantyEnd: parsed.warrantyEnd ?? current.warrantyEnd,
      vendorId: response.vendorId ?? current.vendorId,
      contractId: response.contractId ?? current.contractId,
      departmentId: response.departmentId ?? current.departmentId,
      spec: appendSpec(current.spec, parsed.specExtras),
      qrRaw: response.redactedText,
    },
    notices: buildNotices(response, mode),
  }
}
