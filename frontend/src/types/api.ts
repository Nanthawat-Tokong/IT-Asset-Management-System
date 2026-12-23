export type Role = 'ADMIN' | 'STAFF' | 'USER'

export interface AuthUser {
  id: string
  username: string
  fullName: string
  role: Role
  mustChangePassword: boolean
  /** Signs in with the organisation's directory (AD/LDAP): the password is changed there, not here. */
  isDirectoryAccount: boolean
}

/** GET /auth/account: the signed-in user's own account, read only. */
export interface AccountDto {
  username: string
  fullName: string
  role: Role
  departmentName: string | null
  email: string | null
  isDirectoryAccount: boolean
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
  /** Signs in with the organisation directory; its password is changed and reset there. */
  isDirectoryAccount: boolean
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

export type AuditAction =
  | 'CREATE'
  | 'UPDATE'
  | 'DELETE'
  | 'LOGIN_SUCCESS'
  | 'LOGIN_FAILED'
  | 'ROLE_CHANGE'
  | 'EXPORT'
  | 'LICENSE_KEY_REVEAL'
  | 'LICENSE_KEY_MIGRATION'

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

export interface AssetListItemDto {
  id: string
  assetCode: string
  govAssetNo: string | null
  categoryName: string
  brand: string
  model: string
  serialNumber: string | null
  status: AssetStatus
  locationName: string
  departmentName: string | null
  holderName: string | null
  warrantyEnd: string | null
}

export interface MyAssetDetailDto {
  assetCode: string
  govAssetNo: string | null
  categoryName: string
  brand: string
  model: string
  serialNumber: string | null
  status: AssetStatus
  locationName: string
  departmentName: string | null
  warrantyEnd: string | null
  serviceDeskPhone: string | null
}

export interface AssetDetailDto {
  id: string
  assetCode: string
  govAssetNo: string | null
  categoryId: string
  categoryName: string
  categoryKind: CategoryKind
  brand: string
  model: string
  spec: string | null
  serialNumber: string | null
  purchaseDate: string | null
  purchasePrice: number | null
  vendorId: string | null
  vendorName: string | null
  vendorServiceDeskPhone: string | null
  contractId: string | null
  contractNo: string | null
  warrantyStart: string | null
  warrantyEnd: string | null
  hasLicenseKey: boolean
  licenseExpiry: string | null
  locationId: string
  locationName: string
  departmentId: string | null
  departmentName: string | null
  holderUserId: string | null
  holderName: string | null
  status: AssetStatus
  nextMaintenanceDate: string | null
  qrRaw: string | null
  notes: string | null
  rowVersion: number
  createdAt: string
  updatedAt: string
}

/** The fields that can be edited after an asset exists. */
export interface AssetEditableFields {
  categoryId: string
  brand: string
  model: string
  spec: string | null
  serialNumber: string | null
  govAssetNo: string | null
  purchaseDate: string | null
  purchasePrice: number | null
  vendorId: string | null
  contractId: string | null
  warrantyStart: string | null
  warrantyEnd: string | null
  licenseExpiry: string | null
  nextMaintenanceDate: string | null
  qrRaw: string | null
  notes: string | null
}

export interface CreateAssetRequest extends AssetEditableFields {
  licenseKey: string | null
  locationId: string
  departmentId: string | null
  holderUserId: string | null
  status: AssetStatus
}

export interface UpdateAssetRequest extends AssetEditableFields {
  rowVersion: number
}

export interface RevealedLicenseKey {
  licenseKey: string
}

export interface GovAssetNoProposal {
  proposal: string | null
}

export interface QrParseResult {
  systemAssetCode: string | null
  serialNumber: string | null
  brand: string | null
  model: string | null
  warrantyStart: string | null
  warrantyEnd: string | null
  contractNo: string | null
  vendorName: string | null
  vendorCode: string | null
  serviceDeskPhone: string | null
  departmentName: string | null
  specExtras: string | null
  unreadWarranty: string | null
  hasLicenseKey: boolean
  isRecognized: boolean
}

export interface ExistingAssetRef {
  id: string
  assetCode: string
}

export interface ParseQrResponse {
  parsed: QrParseResult
  vendorId: string | null
  contractId: string | null
  departmentId: string | null
  existingAsset: ExistingAssetRef | null
  redactedText: string
}

export interface ProblemDetails {
  status?: number
  title?: string
  detail?: string
  errors?: Record<string, string[]>
  traceId?: string
  code?: string
}

export type MovementType = 'ASSIGN' | 'UNASSIGN' | 'TRANSFER' | 'LOAN_OUT' | 'LOAN_RETURN' | 'LOAN_HANDOVER'

export interface MovementDto {
  id: string
  type: MovementType
  fromHolderName: string | null
  toHolderName: string | null
  fromLocationName: string | null
  toLocationName: string | null
  fromDepartmentName: string | null
  toDepartmentName: string | null
  loanRequestId: string | null
  performedByName: string
  performedAt: string
  note: string | null
}

export type BulkKind = 'transfer' | 'assign' | 'unassign'

/** Where an asset is, by name, before or after a bulk action. */
export interface BulkPlace {
  location: string
  department: string | null
  holder: string | null
  status: AssetStatus
}

/** One asset of a batch: ok means it passes (preview) or was changed (execute); otherwise reason says why not. */
export interface BulkItemResult {
  assetId: string
  assetCode: string | null
  description: string | null
  ok: boolean
  reason: string | null
  from: BulkPlace | null
  to: BulkPlace | null
}

export interface BulkResult {
  items: BulkItemResult[]
  succeeded: number
  skipped: number
}

export interface BulkBody {
  assetIds: string[]
  note?: string
  toLocationId?: string
  toDepartmentId?: string
  holderId?: string
}

export type LoanStatus = 'PENDING' | 'APPROVED' | 'REJECTED' | 'RETURNED' | 'CANCELLED' | 'HANDED_OVER'

export interface LoanRequestDto {
  id: string
  requesterName: string
  categoryId: string
  categoryName: string
  assetCode: string | null
  purpose: string
  startDate: string
  dueDate: string
  status: LoanStatus
  decisionNote: string | null
  decidedAt: string | null
  returnedAt: string | null
  createdAt: string
  /** While the borrower offers the asset to someone else: their name. */
  handoverToName: string | null
}

/** Someone offers the caller an asset they borrowed. */
export interface LoanHandoverOfferDto {
  loanId: string
  fromName: string
  assetCode: string
  categoryName: string
  dueDate: string
  note: string | null
  offeredAt: string
}

export interface HandoverCandidateDto {
  id: string
  fullName: string
  departmentName: string | null
}

export type MaintenanceStatus = 'OPEN' | 'IN_PROGRESS' | 'SENT_TO_VENDOR' | 'RESOLVED' | 'CANCELLED'

/** A staff member a repair can be given to. */
export interface AssigneeDto {
  id: string
  fullName: string
}

export interface MaintenanceDto {
  id: string
  assetId: string
  assetCode: string
  assetName: string
  kind: 'REPAIR' | 'PREVENTIVE'
  symptom: string
  status: MaintenanceStatus
  reportedByName: string
  assignedToId: string | null
  assignedToName: string | null
  vendorTicketNo: string | null
  cost: number | null
  resolution: string | null
  reportedAt: string
  resolvedAt: string | null
  warrantyEnd: string | null
  serviceDeskPhone: string | null
  contractNo: string | null
}

export type DisposalMethod = 'SALE' | 'AUCTION' | 'EXCHANGE' | 'TRANSFER_OUT' | 'DESTROY'

export interface DepreciationRowDto {
  fiscalYear: number
  fiscalYearBe: number
  periodStart: string
  periodEnd: string
  amount: number
  accumulatedEnd: number
  bookValueEnd: number
}

export interface DepreciationDto {
  assetId: string
  purchasePrice: number | null
  asOf: string
  accumulatedDepreciation: number
  bookValue: number | null
  schedule: DepreciationRowDto[]
}

export type NotificationType =
  | 'WARRANTY_EXPIRING'
  | 'LICENSE_EXPIRING'
  | 'MAINTENANCE_DUE'
  | 'LOAN_OVERDUE'
  | 'LOAN_REQUESTED'
  | 'REPAIR_REPORTED'
  | 'REQUEST_DECIDED'
  | 'REPAIR_ASSIGNED'
  | 'REPAIR_RESOLVED'
  | 'LOAN_HANDOVER'

export interface NotificationDto {
  id: string
  type: NotificationType
  assetId: string | null
  message: string
  link: string | null
  isRead: boolean
  createdAt: string
}

export interface DashboardSummaryDto {
  byStatus: { status: AssetStatus; count: number }[]
  byCategory: { name: string; count: number }[]
  byDepartment: { name: string; count: number }[]
  totalPurchaseValue: number
  totalBookValue: number
  warrantyExpiring30: number
  openRepairs: number
  pendingLoans: number
}

export interface ReportCatalogItem {
  key: string
  title: string
  pdfOnly: boolean
}

export type StockCountStatus = 'OPEN' | 'CLOSED'
export type StockCountResult = 'PENDING' | 'FOUND' | 'MISPLACED' | 'MISSING'
export type ScanOutcome = 'FOUND' | 'MISPLACED' | 'ALREADY_SCANNED' | 'NOT_IN_COUNT' | 'NOT_FOUND'

export interface StockCountDto {
  id: string
  name: string
  fiscalYear: number
  status: StockCountStatus
  openedBy: string
  openedAt: string
  closedAt: string | null
  total: number
  pending: number
  found: number
  misplaced: number
  missing: number
}

export interface StockCountItemDto {
  assetId: string
  assetCode: string
  brand: string | null
  model: string | null
  serialNumber: string | null
  expectedLocationId: string
  expectedLocationName: string
  result: StockCountResult
  foundLocationId: string | null
  foundLocationName: string | null
  scannedAt: string | null
}

export interface ScanResultDto {
  outcome: ScanOutcome
  assetId: string | null
  assetCode: string | null
  assetName: string | null
  rawText: string
}
