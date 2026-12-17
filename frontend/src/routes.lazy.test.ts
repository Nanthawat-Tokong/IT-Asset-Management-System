import type { RouteObject } from 'react-router'
import { describe, expect, it } from 'vitest'
import { routes } from './routes'

// Shown before or instead of a page, so they stay in the first bundle.
const EAGER = new Set(['/login', '/', '*'])

function leaves(list: RouteObject[]): RouteObject[] {
  return list.flatMap((r) => (r.children ? leaves(r.children) : [r]))
}

describe('route code splitting', () => {
  const pages = leaves(routes).filter((r) => r.path && !EAGER.has(r.path))

  it('covers every page route', () => {
    expect(pages.length).toBeGreaterThan(20)
  })

  // The first import of a page compiles it and its libraries (the dashboard's charts are large), so allow time.
  it.each(pages.map((r) => [r.path!, r] as const))(
    '%s loads its page lazily',
    async (_path, route) => {
      expect(route.element).toBeUndefined()
      expect(typeof route.lazy).toBe('function')
      const loaded = await (route.lazy as () => Promise<{ Component?: unknown }>)()
      expect(typeof loaded.Component).toBe('function')
    },
    30_000,
  )
})
