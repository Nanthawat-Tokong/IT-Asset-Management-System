export type Role = 'ADMIN' | 'STAFF' | 'USER'

export interface AuthUser {
  id: string
  username: string
  fullName: string
  role: Role
  mustChangePassword: boolean
}

export interface AuthResponse {
  accessToken: string
  expiresAt: string
  user: AuthUser
}

export interface Paged<T> {
  items: T[]
  page: number
  pageSize: number
  total: number
}

export type AssetStatus = 'IN_USE' | 'SPARE' | 'REPAIR' | 'DISPOSED'
export type CategoryKind = 'HARDWARE' | 'SOFTWARE'

export interface DepartmentDto {
  id: string
  code: string
  name: string
  isActive: boolean
}

export type SaveDepartmentRequest = Omit<DepartmentDto, 'id'>

export interface LocationDto {
  id: string
  code: string
  name: string
  building: string | null
  floor: string | null
  room: string | null
  isActive: boolean
}

export type SaveLocationRequest = Omit<LocationDto, 'id'>

export interface CategoryDto {
  id: string
  code: string
  name: string
  kind: CategoryKind
  govCodePrefix: string | null
  usefulLifeYears: number
  maintenanceIntervalMonths: number | null
  isActive: boolean
}

export type SaveCategoryRequest = Omit<CategoryDto, 'id'>

export interface VendorDto {
  id: string
  name: string
  vendorCode: string | null
  serviceDeskPhone: string | null
  email: string | null
  contactNote: string | null
}

export type SaveVendorRequest = Omit<VendorDto, 'id'>

export interface ContractDto {
  id: string
  contractNo: string
  vendorId: string
  vendorName: string
  startDate: string
  endDate: string
  description: string | null
}

export type SaveContractRequest = Omit<ContractDto, 'id' | 'vendorName'>

export interface UserDto {
  id: string
  username: string
  fullName: string
  email: string | null
  role: Role
  departmentId: string | null
  departmentName: string | null
  isActive: boolean
  mustChangePassword: boolean
  lockedUntil: string | null
  createdAt: string
}

export interface CreateUserRequest {
  username: string
  fullName: string
  email: string | null
  role: Role
  departmentId: string | null
  initialPassword: string
}

export interface UpdateUserRequest {
  fullName: string
  email: string | null
  role: Role
  departmentId: string | null
  isActive: boolean
}

export interface UserLookupDto {
  id: string
  username: string
  fullName: string
  departmentName: string | null
}

export type AuditAction = 'CREATE' | 'UPDATE' | 'DELETE' | 'LOGIN_SUCCESS' | 'LOGIN_FAILED' | 'ROLE_CHANGE' | 'EXPORT'

export interface AuditLogDto {
  id: number
  at: string
  userId: string | null
  userFullName: string | null
  action: AuditAction
  entityType: string
  entityId: string | null
  before: Record<string, unknown> | null
  after: Record<string, unknown> | null
  ip: string | null
}

export interface ProblemDetails {
  status?: number
  title?: string
  detail?: string
  errors?: Record<string, string[]>
  traceId?: string
  code?: string
}
