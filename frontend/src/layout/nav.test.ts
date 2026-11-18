import { describe, expect, it } from 'vitest'
import { homePathFor, visibleNav } from './nav'

describe('visibleNav', () => {
  it('shows only my assets to a regular user', () => {
    expect(visibleNav('USER').map((item) => item.to)).toEqual(['/me'])
  })

  it('hides admin pages from staff', () => {
    const paths = visibleNav('STAFF').map((item) => item.to)

    expect(paths).not.toContain('/admin/users')
    expect(paths).not.toContain('/admin/audit')
    expect(paths).toContain('/assets')
    expect(paths).toContain('/master/vendors')
    expect(paths).toContain('/loans')
    expect(paths).toContain('/maintenance')
  })

  it('shows all eleven pages to an admin', () => {
    expect(visibleNav('ADMIN')).toHaveLength(11)
  })
})

describe('homePathFor', () => {
  it('sends each role to its start page', () => {
    expect(homePathFor('USER')).toBe('/me')
    expect(homePathFor('STAFF')).toBe('/assets')
    expect(homePathFor('ADMIN')).toBe('/assets')
  })
})
