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

// Every entity type the API records in the audit log (also the choices of the audit log's filter).
export const entityTypeLabel: Record<string, string> = {
  Asset: 'ทรัพย์สิน',
  AssetMovement: 'ความเคลื่อนไหว',
  AssetAttachment: 'ไฟล์แนบ',
  LoanRequest: 'คำขอยืม',
  MaintenanceRecord: 'งานซ่อม/บำรุงรักษา',
  Disposal: 'การจำหน่าย',
  StockCount: 'รอบตรวจนับ',
  StockCountItem: 'รายการตรวจนับ',
  Report: 'รายงาน',
  Notification: 'การแจ้งเตือน',
  User: 'ผู้ใช้งาน',
  Department: 'หน่วยงาน',
  Location: 'สถานที่',
  AssetCategory: 'ประเภททรัพย์สิน',
  Vendor: 'ผู้ขาย',
  Contract: 'สัญญา',
  SystemSetting: 'การตั้งค่าระบบ',
}

export const movementTypeLabel = {
  ASSIGN: 'มอบหมาย',
  UNASSIGN: 'คืนเข้าคลัง',
  TRANSFER: 'โอนย้าย',
  LOAN_OUT: 'ให้ยืม',
  LOAN_RETURN: 'รับคืน',
  LOAN_HANDOVER: 'ส่งต่อการยืม',
} as const

export const loanStatusLabel = {
  PENDING: 'รออนุมัติ',
  APPROVED: 'อนุมัติแล้ว (กำลังยืม)',
  REJECTED: 'ไม่อนุมัติ',
  RETURNED: 'คืนแล้ว',
  CANCELLED: 'ยกเลิก',
  HANDED_OVER: 'ส่งต่อแล้ว',
} as const

export const maintenanceStatusLabel = {
  OPEN: 'รอรับงาน',
  IN_PROGRESS: 'กำลังซ่อม',
  SENT_TO_VENDOR: 'ส่งผู้ขายแล้ว',
  RESOLVED: 'เสร็จสิ้น',
  CANCELLED: 'ยกเลิก',
} as const

export const disposalMethodLabel = {
  SALE: 'ขาย',
  AUCTION: 'ขายทอดตลาด',
  EXCHANGE: 'แลกเปลี่ยน',
  TRANSFER_OUT: 'โอนให้หน่วยงานอื่น',
  DESTROY: 'ทำลาย',
} as const

export const stockCountResultLabel = {
  PENDING: 'ยังไม่ตรวจ',
  FOUND: 'พบ',
  MISPLACED: 'ผิดที่',
  MISSING: 'ไม่พบ',
} as const

export const stockCountStatusLabel = { OPEN: 'กำลังตรวจนับ', CLOSED: 'ปิดรอบแล้ว' } as const

export const scanOutcomeLabel = {
  FOUND: 'พบ — ตรงสถานที่',
  MISPLACED: 'พบ — แต่อยู่ผิดที่',
  ALREADY_SCANNED: 'สแกนแล้ว',
  NOT_IN_COUNT: 'ไม่อยู่ในรอบนี้',
  NOT_FOUND: 'ไม่พบในระบบ',
} as const
