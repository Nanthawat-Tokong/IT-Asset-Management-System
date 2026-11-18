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
  LICENSE_KEY_REVEAL: 'ดู License Key',
  LICENSE_KEY_MIGRATION: 'ย้าย License Key',
} as const

export const entityTypeLabel: Record<string, string> = {
  Asset: 'ทรัพย์สิน',
  User: 'ผู้ใช้งาน',
  Department: 'หน่วยงาน',
  Location: 'สถานที่',
  AssetCategory: 'ประเภททรัพย์สิน',
  Vendor: 'ผู้ขาย',
  Contract: 'สัญญา',
}

export const movementTypeLabel = {
  ASSIGN: 'มอบหมาย',
  UNASSIGN: 'คืนเข้าคลัง',
  TRANSFER: 'โอนย้าย',
  LOAN_OUT: 'ให้ยืม',
  LOAN_RETURN: 'รับคืน',
} as const
