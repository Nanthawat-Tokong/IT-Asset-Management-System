import { act, renderHook } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { applyTheme, initialTheme, THEME_KEY, useTheme } from './theme'

function prefersDark(dark: boolean) {
  vi.stubGlobal('matchMedia', (query: string) => ({ matches: dark && query === '(prefers-color-scheme: dark)' }))
}

afterEach(() => {
  localStorage.clear()
  document.documentElement.classList.remove('dark')
  document.documentElement.style.colorScheme = ''
  vi.unstubAllGlobals()
})

describe('initialTheme', () => {
  it('follows the computer setting when nothing was chosen', () => {
    prefersDark(true)
    expect(initialTheme()).toBe('dark')
    prefersDark(false)
    expect(initialTheme()).toBe('light')
  })

  it('a saved choice wins over the computer setting', () => {
    prefersDark(true)
    localStorage.setItem(THEME_KEY, 'light')
    expect(initialTheme()).toBe('light')
  })

  it('ignores a saved value it does not know', () => {
    prefersDark(false)
    localStorage.setItem(THEME_KEY, 'purple')
    expect(initialTheme()).toBe('light')
  })
})

describe('applyTheme', () => {
  it('puts the dark class and colour scheme on <html>', () => {
    applyTheme('dark')
    expect(document.documentElement).toHaveClass('dark')
    expect(document.documentElement.style.colorScheme).toBe('dark')

    applyTheme('light')
    expect(document.documentElement).not.toHaveClass('dark')
    expect(document.documentElement.style.colorScheme).toBe('light')
  })
})

describe('useTheme', () => {
  it('toggles, applies and remembers the choice', () => {
    prefersDark(false)
    const { result } = renderHook(() => useTheme())
    expect(result.current.theme).toBe('light')

    act(() => result.current.toggle())
    expect(result.current.theme).toBe('dark')
    expect(document.documentElement).toHaveClass('dark')
    expect(localStorage.getItem(THEME_KEY)).toBe('dark')

    act(() => result.current.toggle())
    expect(result.current.theme).toBe('light')
    expect(localStorage.getItem(THEME_KEY)).toBe('light')
  })

  it('every user of the hook sees the same theme', () => {
    prefersDark(false)
    const a = renderHook(() => useTheme())
    const b = renderHook(() => useTheme())

    act(() => a.result.current.toggle())
    expect(b.result.current.theme).toBe('dark')
  })
})
