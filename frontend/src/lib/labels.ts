export const assetStatusLabel = {
  IN_USE: 'ใช้งาน',
  SPARE: 'สำรอง',
  REPAIR: 'ซ่อม',
  DISPOSED: 'จำหน่าย',
} as const

export const roleLabel = {
  ADMIN: 'ผู้ดูแลระบบ',
  STAFF: 'เจ้าหน้าที่',
  USER: 'ผู้ใช้ทั่วไป',
} as const

export const categoryKindLabel = {
  HARDWARE: 'ฮาร์ดแวร์',
  SOFTWARE: 'ซอฟต์แวร์',
} as const

export const auditActionLabel = {
  CREATE: 'สร้าง',
  UPDATE: 'แก้ไข',
  DELETE: 'ลบ',
  LOGIN_SUCCESS: 'เข้าสู่ระบบ',
  LOGIN_FAILED: 'เข้าสู่ระบบไม่สำเร็จ',
  ROLE_CHANGE: 'เปลี่ยนบทบาท',
  EXPORT: 'ส่งออก',
} as const
