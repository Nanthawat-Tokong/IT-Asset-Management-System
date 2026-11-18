import { z } from 'zod'
import { hasChristianYear } from '../../lib/dates'

export const CHRISTIAN_YEAR_MESSAGE = 'กรุณาระบุปีเป็น ค.ศ. เช่น 2025'

const isBlankOrChristianYear = (date: string) => date === '' || hasChristianYear(date)

/** A date input that may stay empty. */
export const optionalDate = z.string().refine(isBlankOrChristianYear, CHRISTIAN_YEAR_MESSAGE)

// These mirror the API's validators so most mistakes are caught before sending.
const code = z
  .string()
  .trim()
  .min(1, 'กรุณากรอกรหัส')
  .max(20, 'รหัสต้องไม่เกิน 20 ตัวอักษร')
  .regex(/^[A-Za-z0-9._-]+$/, 'รหัสใช้ได้เฉพาะ A-Z, a-z, 0-9, จุด, ขีดกลาง และขีดล่าง')

const name = z.string().trim().min(1, 'กรุณากรอกชื่อ').max(200, 'ชื่อต้องไม่เกิน 200 ตัวอักษร')
const shortText = z.string().trim().max(100, 'ต้องไม่เกิน 100 ตัวอักษร')

export const departmentSchema = z.object({ code, name, isActive: z.boolean() })
export type DepartmentValues = z.infer<typeof departmentSchema>

export const locationSchema = z.object({
  code,
  name,
  building: shortText,
  floor: shortText,
  room: shortText,
  isActive: z.boolean(),
})
export type LocationValues = z.infer<typeof locationSchema>

export const categorySchema = z.object({
  code,
  name,
  kind: z.enum(['HARDWARE', 'SOFTWARE']),
  govCodePrefix: z
    .string()
    .trim()
    .max(20, 'ต้องไม่เกิน 20 ตัวอักษร')
    .regex(/^$|^[0-9]+(-[0-9]+)*$/, 'รหัสครุภัณฑ์ต้องเป็นตัวเลขคั่นด้วยขีด เช่น 7440-001'),
  usefulLifeYears: z
    .number({ error: 'กรุณากรอกอายุการใช้งาน' })
    .int('ต้องเป็นจำนวนเต็ม')
    .min(1, 'อายุการใช้งานต้องอยู่ระหว่าง 1-50 ปี')
    .max(50, 'อายุการใช้งานต้องอยู่ระหว่าง 1-50 ปี'),
  maintenanceIntervalMonths: z
    .number({ error: 'ต้องเป็นตัวเลข' })
    .int('ต้องเป็นจำนวนเต็ม')
    .min(1, 'รอบบำรุงรักษาต้องอยู่ระหว่าง 1-120 เดือน')
    .max(120, 'รอบบำรุงรักษาต้องอยู่ระหว่าง 1-120 เดือน')
    .nullable(),
  isActive: z.boolean(),
})
export type CategoryValues = z.infer<typeof categorySchema>

export const vendorSchema = z.object({
  name,
  vendorCode: z.string().trim().max(50, 'ต้องไม่เกิน 50 ตัวอักษร'),
  serviceDeskPhone: shortText,
  email: z.union([z.literal(''), z.email('รูปแบบอีเมลไม่ถูกต้อง').max(200, 'ต้องไม่เกิน 200 ตัวอักษร')]),
  contactNote: z.string().trim().max(1000, 'ต้องไม่เกิน 1000 ตัวอักษร'),
})
export type VendorValues = z.infer<typeof vendorSchema>

export const contractSchema = z
  .object({
    contractNo: z.string().trim().min(1, 'กรุณากรอกเลขที่สัญญา').max(100, 'ต้องไม่เกิน 100 ตัวอักษร'),
    vendorId: z.string().min(1, 'กรุณาเลือกผู้ขาย'),
    startDate: z.string().min(1, 'กรุณาระบุวันเริ่ม').refine(isBlankOrChristianYear, CHRISTIAN_YEAR_MESSAGE),
    endDate: z.string().min(1, 'กรุณาระบุวันสิ้นสุด').refine(isBlankOrChristianYear, CHRISTIAN_YEAR_MESSAGE),
    description: z.string().trim().max(1000, 'ต้องไม่เกิน 1000 ตัวอักษร'),
  })
  .refine((values) => !values.startDate || !values.endDate || values.endDate >= values.startDate, {
    path: ['endDate'],
    message: 'วันสิ้นสุดต้องไม่ก่อนวันเริ่ม',
  })
export type ContractValues = z.infer<typeof contractSchema>

/** Optional text inputs are empty strings in forms and null in the API. */
export function emptyToNull(value: string): string | null {
  return value === '' ? null : value
}

/** For `register`: an empty number input means "no value". */
export function numberOrNull(value: unknown): number | null {
  return value === '' || value === null || value === undefined ? null : Number(value)
}
