import { describe, expect, it } from 'vitest'
import { formatThaiDate, formatThaiDateTime, hasChristianYear, startOfBangkokDay, startOfNextBangkokDay, toBuddhistYear, toChristianYear } from './dates'

describe('hasChristianYear', () => {
  it.each(['2025-04-01', '1950-01-01', '2200-12-31'])('accepts %s', (date) => {
    expect(hasChristianYear(date)).toBe(true)
  })

  it.each(['2568-04-01', '2201-01-01', '1949-12-31', '0025-04-01', '12568-04-01', 'not-a-date'])('refuses %s', (date) => {
    expect(hasChristianYear(date)).toBe(false)
  })
})

describe('formatThaiDate', () => {
  it('shows ISO dates as short Thai dates in the Buddhist era', () => {
    expect(formatThaiDate('2025-04-01')).toBe('1 เม.ย. 2568')
    expect(formatThaiDate('2028-03-31')).toBe('31 มี.ค. 2571')
  })

  it('shows a dash when there is no date', () => {
    expect(formatThaiDate(null)).toBe('-')
    expect(formatThaiDate(undefined)).toBe('-')
    expect(formatThaiDate('')).toBe('-')
  })

  it('shows a dash for text that is not a date', () => {
    expect(formatThaiDate('not-a-date')).toBe('-')
  })
})

describe('formatThaiDateTime', () => {
  it('converts UTC to Thai time', () => {
    expect(formatThaiDateTime('2025-04-01T03:05:00Z')).toBe('1 เม.ย. 2568 10:05')
  })

  it('rolls over to the next day in Thai time', () => {
    expect(formatThaiDateTime('2025-03-31T20:00:00Z')).toBe('1 เม.ย. 2568 03:00')
  })

  it('shows a dash when there is no value', () => {
    expect(formatThaiDateTime(null)).toBe('-')
    expect(formatThaiDateTime('nope')).toBe('-')
  })
})

describe('toBuddhistYear', () => {
  it('adds 543 years', () => {
    expect(toBuddhistYear(2025)).toBe(2568)
  })
})

describe('toChristianYear', () => {
  it('turns a Buddhist year into the Christian year', () => {
    expect(toChristianYear(2569)).toBe(2026)
  })

  it('keeps a year already typed in the Christian era', () => {
    expect(toChristianYear(2026)).toBe(2026)
  })
})

describe('Bangkok day boundaries', () => {
  it('starts a day at midnight Thai time', () => {
    expect(startOfBangkokDay('2025-04-01')).toBe('2025-03-31T17:00:00.000Z')
  })

  it('finds the start of the following day, across a month end', () => {
    expect(startOfNextBangkokDay('2025-03-31')).toBe('2025-03-31T17:00:00.000Z')
  })
})
