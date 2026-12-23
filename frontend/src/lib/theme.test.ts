import { act, renderHook } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { applyTheme, initialTheme, resetThemeForTests, THEME_KEY, useTheme, useThemePreference } from './theme'

let systemListeners: (() => void)[] = []
let systemDark = false

function prefersDark(dark: boolean) {
  systemDark = dark
  vi.stubGlobal('matchMedia', (query: string) => ({
    get matches() {
      return systemDark && query === '(prefers-color-scheme: dark)'
    },
    addEventListener: (_: string, listener: () => void) => systemListeners.push(listener),
    removeEventListener: (_: string, listener: () => void) => {
      systemListeners = systemListeners.filter((l) => l !== listener)
    },
  }))
}

function changeSystemTheme(dark: boolean) {
  systemDark = dark
  systemListeners.forEach((listener) => listener())
}

afterEach(() => {
  resetThemeForTests()
  systemListeners = []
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

  it('follows a later change of the computer setting until the user picks one', () => {
    prefersDark(false)
    const { result } = renderHook(() => useTheme())

    act(() => changeSystemTheme(true))
    expect(result.current.theme).toBe('dark')
    expect(document.documentElement).toHaveClass('dark')

    act(() => result.current.toggle())
    act(() => changeSystemTheme(true))
    expect(result.current.theme).toBe('light')
  })

  it('follows a switch made in another tab', () => {
    prefersDark(false)
    const { result } = renderHook(() => useTheme())

    act(() => {
      localStorage.setItem(THEME_KEY, 'dark')
      window.dispatchEvent(new StorageEvent('storage', { key: THEME_KEY, newValue: 'dark' }))
    })
    expect(result.current.theme).toBe('dark')
    expect(document.documentElement).toHaveClass('dark')
  })
})

describe('useThemePreference', () => {
  it('chooses light, dark, or back to following the computer', () => {
    prefersDark(true)
    const { result } = renderHook(() => useThemePreference())
    expect(result.current.preference).toBe('system')

    act(() => result.current.setPreference('light'))
    expect(result.current.preference).toBe('light')
    expect(localStorage.getItem(THEME_KEY)).toBe('light')
    expect(document.documentElement).not.toHaveClass('dark')

    act(() => result.current.setPreference('system'))
    expect(result.current.preference).toBe('system')
    expect(localStorage.getItem(THEME_KEY)).toBeNull()
    expect(document.documentElement).toHaveClass('dark')

    act(() => changeSystemTheme(false))
    expect(document.documentElement).not.toHaveClass('dark')
  })

  it('the top-bar switch turns a "system" preference into a fixed choice', () => {
    prefersDark(false)
    const preference = renderHook(() => useThemePreference())
    const theme = renderHook(() => useTheme())

    act(() => theme.result.current.toggle())
    expect(preference.result.current.preference).toBe('dark')
  })
})
