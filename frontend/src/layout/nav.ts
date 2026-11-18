import type { Role } from '../types/api'

export interface NavItem {
  label: string
  to: string
  roles: Role[]
  group?: string
}

const ALL_ROLES: Role[] = ['ADMIN', 'STAFF', 'USER']
const STAFF_ROLES: Role[] = ['ADMIN', 'STAFF']
const ADMIN_ONLY: Role[] = ['ADMIN']
const MASTER_DATA = 'ข้อมูลหลัก'
const ADMINISTRATION = 'ผู้ดูแลระบบ'

const NAV_ITEMS: NavItem[] = [
  { label: 'แดชบอร์ด', to: '/dashboard', roles: STAFF_ROLES },
  { label: 'ทรัพย์สิน', to: '/assets', roles: STAFF_ROLES },
  { label: 'คำขอยืม', to: '/loans', roles: STAFF_ROLES },
  { label: 'งานซ่อม', to: '/maintenance', roles: STAFF_ROLES },
  { label: 'ตรวจนับ', to: '/stock-counts', roles: STAFF_ROLES },
  { label: 'รายงาน', to: '/reports', roles: STAFF_ROLES },
  { label: 'ทรัพย์สินของฉัน', to: '/me', roles: ALL_ROLES },
  { label: 'หน่วยงาน', to: '/master/departments', roles: STAFF_ROLES, group: MASTER_DATA },
  { label: 'สถานที่', to: '/master/locations', roles: STAFF_ROLES, group: MASTER_DATA },
  { label: 'ประเภททรัพย์สิน', to: '/master/categories', roles: STAFF_ROLES, group: MASTER_DATA },
  { label: 'ผู้ขาย', to: '/master/vendors', roles: STAFF_ROLES, group: MASTER_DATA },
  { label: 'สัญญา', to: '/master/contracts', roles: STAFF_ROLES, group: MASTER_DATA },
  { label: 'ผู้ใช้งาน', to: '/admin/users', roles: ADMIN_ONLY, group: ADMINISTRATION },
  { label: 'ประวัติการใช้งานระบบ', to: '/admin/audit', roles: ADMIN_ONLY, group: ADMINISTRATION },
  { label: 'ตั้งค่าระบบ', to: '/admin/settings', roles: ADMIN_ONLY, group: ADMINISTRATION },
]

export function visibleNav(role: Role): NavItem[] {
  return NAV_ITEMS.filter((item) => item.roles.includes(role))
}

export function homePathFor(role: Role): string {
  return role === 'USER' ? '/me' : '/dashboard'
}
