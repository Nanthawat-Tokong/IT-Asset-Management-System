import { useSyncExternalStore } from 'react'

export type Theme = 'light' | 'dark'
/** What the user picked: a fixed theme, or "system" to follow the computer setting. */
export type ThemePreference = Theme | 'system'
// public/theme-init.js reads the same key before the first paint: keep the two in step.
export const THEME_KEY = 'itasset.theme'
const SYSTEM_DARK = '(prefers-color-scheme: dark)'

function savedTheme(): Theme | undefined {
  try {
    const saved = localStorage.getItem(THEME_KEY)
    if (saved === 'light' || saved === 'dark') return saved
  } catch {
    // Storage can be blocked (private mode); fall back to the computer setting.
  }
  return undefined
}

function systemTheme(): Theme {
  return window.matchMedia?.(SYSTEM_DARK).matches ? 'dark' : 'light'
}

/** The saved choice, or the computer's own setting when nothing was chosen yet. */
export function initialTheme(): Theme {
  return savedTheme() ?? systemTheme()
}

/** Switches the page colours: index.css keys every dark colour off the `dark` class on <html>. */
export function applyTheme(theme: Theme) {
  const root = document.documentElement
  root.classList.toggle('dark', theme === 'dark')
  root.style.colorScheme = theme
}

const listeners = new Set<() => void>()
let current: Theme | undefined

function getTheme(): Theme {
  current ??= initialTheme()
  return current
}

const notify = () => listeners.forEach((listener) => listener())

function show(theme: Theme) {
  if (theme === current) return
  current = theme
  applyTheme(theme)
  notify()
}

function setPreference(preference: ThemePreference) {
  try {
    if (preference === 'system') localStorage.removeItem(THEME_KEY)
    else localStorage.setItem(THEME_KEY, preference)
  } catch {
    // Not remembered, but the switch still works for this visit.
  }
  show(preference === 'system' ? systemTheme() : preference)
  // The preference can change while the theme stays the same (dark -> system on a dark computer).
  notify()
}

const getPreference = (): ThemePreference => savedTheme() ?? 'system'

// Until the user picks a theme the page follows the computer setting, also when it changes later.
const onSystemChange = () => {
  if (!savedTheme()) show(systemTheme())
}
// A switch made in another tab of this site.
const onStorage = (event: StorageEvent) => {
  if (event.key !== THEME_KEY && event.key !== null) return
  show(initialTheme())
  notify()
}

function subscribe(listener: () => void) {
  if (listeners.size === 0) {
    window.matchMedia?.(SYSTEM_DARK).addEventListener?.('change', onSystemChange)
    window.addEventListener('storage', onStorage)
  }
  listeners.add(listener)
  return () => {
    listeners.delete(listener)
    if (listeners.size === 0) {
      window.matchMedia?.(SYSTEM_DARK).removeEventListener?.('change', onSystemChange)
      window.removeEventListener('storage', onStorage)
    }
  }
}

/** Call once before the first render (public/theme-init.js has usually done it already). */
export function startTheme() {
  current = initialTheme()
  applyTheme(current)
}

/** Forgets the remembered theme between tests. */
export function resetThemeForTests() {
  current = undefined
}

/** The theme on screen, and the top-bar switch (which always fixes a choice). */
export function useTheme() {
  const theme = useSyncExternalStore(subscribe, getTheme)
  return { theme, toggle: () => setPreference(theme === 'dark' ? 'light' : 'dark') }
}

/** For the account settings page: light, dark, or follow the computer. */
export function useThemePreference() {
  const preference = useSyncExternalStore(subscribe, getPreference)
  return { preference, setPreference }
}
