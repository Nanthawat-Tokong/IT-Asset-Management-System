import { describe, expect, it } from 'vitest'
import { entityTypeLabel } from './labels'

// Every entity type the API writes to the audit log: the AuditInterceptor records all entities except AuditLog and
// RefreshToken, and report exports are recorded as "Report".
const auditedEntityTypes = [
  'Asset',
  'AssetAttachment',
  'AssetMovement',
  'AssetCategory',
  'Contract',
  'Department',
  'Disposal',
  'LoanRequest',
  'Location',
  'MaintenanceRecord',
  'Notification',
  'Report',
  'StockCount',
  'StockCountItem',
  'SystemSetting',
  'User',
  'Vendor',
]

describe('entityTypeLabel', () => {
  it.each(auditedEntityTypes)('names %s in Thai for the audit log', (type) => {
    expect(entityTypeLabel[type]).toMatch(/[฀-๿]/)
  })
})
