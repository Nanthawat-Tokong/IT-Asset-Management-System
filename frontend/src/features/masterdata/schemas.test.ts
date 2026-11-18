import { describe, expect, it } from 'vitest'
import { CHRISTIAN_YEAR_MESSAGE, contractSchema } from './schemas'

const contract = { contractNo: 'C-1', vendorId: 'v1', startDate: '2025-04-01', endDate: '2028-03-31', description: '' }

describe('contractSchema', () => {
  it('accepts dates in the Christian calendar', () => {
    expect(contractSchema.safeParse(contract).success).toBe(true)
  })

  it('refuses Buddhist years in both dates', () => {
    const result = contractSchema.safeParse({ ...contract, startDate: '2568-04-01', endDate: '2571-03-31' })

    expect(result.error?.issues.map((issue) => [issue.path[0], issue.message])).toEqual([
      ['startDate', CHRISTIAN_YEAR_MESSAGE],
      ['endDate', CHRISTIAN_YEAR_MESSAGE],
    ])
  })

  it('still asks for missing dates', () => {
    const result = contractSchema.safeParse({ ...contract, startDate: '' })

    expect(result.error?.issues.map((issue) => issue.message)).toEqual(['กรุณาระบุวันเริ่ม'])
  })
})
