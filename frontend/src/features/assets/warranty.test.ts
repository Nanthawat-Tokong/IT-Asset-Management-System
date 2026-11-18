import { describe, expect, it } from 'vitest'
import { addDays, todayInBangkok, warrantyTone } from './warranty'

const TODAY = '2026-11-18'

describe('warrantyTone', () => {
  it('has no tone without a date', () => {
    expect(warrantyTone(null, TODAY)).toBe('none')
  })

  it('is expired before today', () => {
    expect(warrantyTone('2026-11-17', TODAY)).toBe('expired')
  })

  it('is soon on the last day and up to 30 days ahead', () => {
    expect(warrantyTone(TODAY, TODAY)).toBe('soon')
    expect(warrantyTone('2026-12-18', TODAY)).toBe('soon')
  })

  it('is ok from 31 days ahead', () => {
    expect(warrantyTone('2026-12-19', TODAY)).toBe('ok')
  })
})

describe('addDays', () => {
  it('crosses month and year ends', () => {
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01')
  })
})

describe('todayInBangkok', () => {
  it('uses the Thai date', () => {
    expect(todayInBangkok(new Date('2025-03-31T20:00:00Z'))).toBe('2025-04-01')
  })
})
