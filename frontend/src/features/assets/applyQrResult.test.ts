import { describe, expect, it } from 'vitest'
import type { ParseQrResponse, QrParseResult } from '../../types/api'
import { applyQrResult } from './applyQrResult'
import { emptyAssetValues } from './assetSchema'

const RAW = 'ข้อความดิบจาก QR'

const parsed: QrParseResult = {
  systemAssetCode: null,
  serialNumber: '4CE509C1PX',
  brand: 'HP',
  model: 'ProDesk 400 G9 Small Form Factor',
  warrantyStart: '2025-04-01',
  warrantyEnd: '2028-03-31',
  contractNo: 'จพ.(สบส.) 038/2568',
  vendorName: 'บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด',
  vendorCode: 'SO-SM0168002',
  serviceDeskPhone: 'Voice 1133/Tel.02-202-1133',
  departmentName: 'ฝ่ายพัฒนาระบบธุรกิจหลัก',
  specExtras: 'ขนาดหน้าจอ: 23.8 นิ้ว (PC Type2)',
  unreadWarranty: null,
  hasLicenseKey: false,
  isRecognized: true,
}

const matched: ParseQrResponse = {
  parsed,
  vendorId: 'v1',
  contractId: 'c1',
  departmentId: 'd1',
  existingAsset: null,
  redactedText: RAW,
}

const nothingParsed: QrParseResult = {
  ...parsed,
  serialNumber: null,
  brand: null,
  model: null,
  warrantyStart: null,
  warrantyEnd: null,
  contractNo: null,
  vendorName: null,
  vendorCode: null,
  serviceDeskPhone: null,
  departmentName: null,
  specExtras: null,
  isRecognized: false,
}

describe('applyQrResult', () => {
  it('fills the form from a fully matched QR', () => {
    const { values, notices } = applyQrResult(matched, { ...emptyAssetValues, spec: 'เดิม' }, 'create')

    expect(values).toMatchObject({
      serialNumber: '4CE509C1PX',
      brand: 'HP',
      model: 'ProDesk 400 G9 Small Form Factor',
      warrantyStart: '2025-04-01',
      warrantyEnd: '2028-03-31',
      vendorId: 'v1',
      contractId: 'c1',
      departmentId: 'd1',
      spec: 'เดิม\nขนาดหน้าจอ: 23.8 นิ้ว (PC Type2)',
      qrRaw: RAW,
    })
    expect(notices).toEqual([])
  })

  it('does not repeat the extra details when the same QR is read twice', () => {
    const first = applyQrResult(matched, emptyAssetValues, 'create').values

    expect(applyQrResult(matched, first, 'create').values.spec).toBe('ขนาดหน้าจอ: 23.8 นิ้ว (PC Type2)')
  })

  it('adds vendor-missing notice when vendor not matched', () => {
    const { notices } = applyQrResult({ ...matched, vendorId: null }, emptyAssetValues, 'create')

    expect(notices).toHaveLength(1)
    expect(notices[0].kind).toBe('vendor-missing')
    expect(notices[0].text).toContain('บริษัท มิชชั่น อินโฟ เทคโนโลยี จำกัด')
  })

  it('adds contract-missing and department-missing notices', () => {
    const { notices } = applyQrResult({ ...matched, contractId: null, departmentId: null }, emptyAssetValues, 'create')

    expect(notices.map((notice) => notice.kind)).toEqual(['contract-missing', 'department-missing'])
  })

  it('adds existing-asset notice', () => {
    const { notices } = applyQrResult(
      { ...matched, existingAsset: { id: 'a1', assetCode: 'IT-000001' } },
      emptyAssetValues,
      'create',
    )

    expect(notices).toEqual([expect.objectContaining({ kind: 'existing-asset', assetId: 'a1' })])
    expect(notices[0].text).toContain('IT-000001')
  })

  it('keeps current values for fields missing in result', () => {
    const { values } = applyQrResult(
      { ...matched, parsed: { ...parsed, brand: null } },
      { ...emptyAssetValues, brand: 'Dell' },
      'create',
    )

    expect(values.brand).toBe('Dell')
  })

  it('reports warranty text that could not be read', () => {
    const { values, notices } = applyQrResult(
      { ...matched, parsed: { ...parsed, warrantyStart: null, warrantyEnd: null, unreadWarranty: '3 ปี' } },
      emptyAssetValues,
      'create',
    )

    expect(values.warrantyEnd).toBe('')
    expect(notices).toEqual([expect.objectContaining({ kind: 'warranty-unread' })])
    expect(notices[0].text).toContain('3 ปี')
  })

  it('shows the raw text and changes nothing else when the QR is not understood', () => {
    const current = { ...emptyAssetValues, brand: 'Dell' }

    const { values, notices } = applyQrResult(
      { parsed: nothingParsed, vendorId: null, contractId: null, departmentId: null, existingAsset: null, redactedText: RAW },
      current,
      'create',
    )

    expect(values).toEqual({ ...current, qrRaw: RAW })
    expect(notices).toEqual([expect.objectContaining({ kind: 'unrecognized', rawText: RAW })])
  })

  it('keeps and shows only the masked text', () => {
    const masked = 'License Key: ***'

    const { values, notices } = applyQrResult(
      { ...matched, parsed: { ...nothingParsed, hasLicenseKey: true, isRecognized: false }, redactedText: masked },
      emptyAssetValues,
      'create',
    )

    expect(values.qrRaw).toBe(masked)
    expect(notices.find((notice) => notice.kind === 'unrecognized')?.rawText).toBe(masked)
  })

  it('says a key from the QR will be encrypted when creating', () => {
    const { notices } = applyQrResult({ ...matched, parsed: { ...parsed, hasLicenseKey: true } }, emptyAssetValues, 'create')

    expect(notices).toEqual([expect.objectContaining({ kind: 'license-found' })])
    expect(notices[0].text).toContain('เข้ารหัส')
  })

  it('says where to change the key when editing', () => {
    const { notices } = applyQrResult({ ...matched, parsed: { ...parsed, hasLicenseKey: true } }, emptyAssetValues, 'edit')

    expect(notices).toEqual([expect.objectContaining({ kind: 'license-found' })])
    expect(notices[0].text).toContain('หน้ารายละเอียด')
  })

  it('reports a system code that does not exist', () => {
    const { notices } = applyQrResult(
      {
        parsed: { ...nothingParsed, systemAssetCode: 'IT-999999', isRecognized: true },
        vendorId: null,
        contractId: null,
        departmentId: null,
        existingAsset: null,
        redactedText: 'IT-999999',
      },
      emptyAssetValues,
      'create',
    )

    expect(notices).toEqual([expect.objectContaining({ kind: 'unrecognized' })])
    expect(notices[0].text).toContain('IT-999999')
  })
})
