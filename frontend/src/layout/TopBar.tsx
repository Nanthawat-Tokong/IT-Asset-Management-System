import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { Icon } from '../components/icons'
import { useUnreadCount } from '../features/notifications/api'
import { ApiError, apiFetch } from '../lib/api'
import { roleLabel } from '../lib/labels'
import { useTheme } from '../lib/theme'
import { SIDEBAR_ID } from './Sidebar'

const iconButton =
  'relative flex h-11 w-11 shrink-0 items-center justify-center rounded-full border border-gray-200 bg-surface text-gray-500 hover:bg-gray-100 hover:text-gray-700'

function UserMenu() {
  const { user, logout } = useAuth()
  const [open, setOpen] = useState(false)
  const box = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open) return
    const onClick = (event: MouseEvent) => {
      if (!box.current?.contains(event.target as Node)) setOpen(false)
    }
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setOpen(false)
    }
    document.addEventListener('mousedown', onClick)
    document.addEventListener('keydown', onKey)
    return () => {
      document.removeEventListener('mousedown', onClick)
      document.removeEventListener('keydown', onKey)
    }
  }, [open])

  if (!user) return null
  return (
    <div ref={box} className="relative min-w-0">
      <button
        type="button"
        aria-haspopup="menu"
        aria-expanded={open}
        onClick={() => setOpen((value) => !value)}
        className="flex min-w-0 items-center gap-2 rounded-full py-1 pr-2 pl-1 text-left hover:bg-gray-100"
      >
        <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-full bg-brand-50 text-brand-500">
          <Icon name="user" />
        </span>
        <span className="hidden min-w-0 sm:block">
          <span className="block max-w-[12rem] truncate text-sm font-medium text-gray-800">{user.fullName}</span>
          <span className="block text-xs text-gray-500">{roleLabel[user.role]}</span>
        </span>
        <Icon name="chevron" className={`h-4 w-4 shrink-0 text-gray-500 transition-transform ${open ? 'rotate-180' : ''}`} />
      </button>
      {open && (
        <div role="menu" className="absolute right-0 z-50 mt-2 w-64 max-w-[calc(100vw-2rem)] rounded-2xl border border-gray-200 bg-surface p-3 shadow-theme-xl">
          <div className="border-b border-gray-200 px-2 pb-3">
            <p className="truncate text-sm font-medium text-gray-800">{user.fullName}</p>
            <p className="truncate text-xs text-gray-500">{`${user.username} · ${roleLabel[user.role]}`}</p>
          </div>
          <Link
            to="/account"
            role="menuitem"
            onClick={() => setOpen(false)}
            className="mt-1 flex w-full items-center gap-3 rounded-lg px-3 py-2.5 text-sm font-medium text-gray-700 hover:bg-gray-100"
          >
            <Icon name="settings" className="h-5 w-5 text-gray-500" />
            ตั้งค่าบัญชี
          </Link>
          <button
            type="button"
            role="menuitem"
            onClick={() => {
              setOpen(false)
              void logout()
            }}
            className="mt-1 flex w-full items-center gap-3 rounded-lg px-3 py-2.5 text-sm font-medium text-gray-700 hover:bg-gray-100"
          >
            <Icon name="logout" className="h-5 w-5 text-gray-500" />
            ออกจากระบบ
          </button>
        </div>
      )}
    </div>
  )
}

/**
 * Staff and admins type an asset code to open that asset, or any other text (serial, government number,
 * brand, model) to see the matching assets in the asset list.
 */
function AssetSearch() {
  const navigate = useNavigate()
  const [text, setText] = useState('')
  const [busy, setBusy] = useState(false)

  const search = async (event: FormEvent) => {
    event.preventDefault()
    const q = text.trim()
    if (!q || busy) return
    setBusy(true)
    try {
      const asset = await apiFetch<{ id: string }>(`/assets/by-code/${encodeURIComponent(q.toUpperCase())}`)
      setText('')
      void navigate(`/assets/${asset.id}`)
    } catch (error) {
      if (error instanceof ApiError && error.status !== 404) throw error
      void navigate(`/assets?${new URLSearchParams({ q })}`)
    } finally {
      setBusy(false)
    }
  }

  return (
    <form role="search" onSubmit={(event) => void search(event)} className="hidden min-w-0 flex-1 md:block md:max-w-md">
      <div className="relative">
        <Icon name="search" className="pointer-events-none absolute top-1/2 left-3 h-5 w-5 -translate-y-1/2 text-gray-400" />
        <input
          type="search"
          aria-label="ค้นหาทรัพย์สิน"
          placeholder="ค้นหารหัส, Serial, เลขครุภัณฑ์"
          value={text}
          onChange={(event) => setText(event.target.value)}
          className="h-11 w-full rounded-lg border border-gray-200 bg-surface py-2 pr-3 pl-10 text-sm text-gray-800 placeholder:text-gray-400 focus:border-brand-300 focus:ring-3 focus:ring-brand-500/10 focus:outline-none"
        />
      </div>
    </form>
  )
}

function ThemeToggle() {
  const { theme, toggle } = useTheme()
  const dark = theme === 'dark'
  return (
    <button type="button" onClick={toggle} className={iconButton} aria-label={dark ? 'เปลี่ยนเป็นโหมดสว่าง' : 'เปลี่ยนเป็นโหมดมืด'}>
      <Icon name={dark ? 'sun' : 'moon'} />
    </button>
  )
}

export function TopBar({ onMenu, menuOpen }: { onMenu: () => void; menuOpen: boolean }) {
  const { user } = useAuth()
  const unread = useUnreadCount()
  const count = unread.data?.count ?? 0

  return (
    <header className="sticky top-0 z-30 flex h-16 items-center gap-3 border-b border-gray-200 bg-surface px-4 md:px-6">
      <button
        type="button"
        aria-label="เปิดเมนู"
        aria-expanded={menuOpen}
        aria-controls={SIDEBAR_ID}
        onClick={onMenu}
        className={`${iconButton} rounded-lg lg:hidden`}
      >
        <Icon name="menu" />
      </button>
      {user && user.role !== 'USER' && <AssetSearch />}
      <div className="ml-auto flex min-w-0 items-center gap-3">
        <ThemeToggle />
        <Link to="/notifications" className={iconButton} aria-label={`การแจ้งเตือน (ยังไม่อ่าน ${count})`}>
          <Icon name="bell" />
          {count > 0 && (
            <span className="absolute -top-1 -right-1 min-w-5 rounded-full bg-red-500 px-1 text-center text-[11px] leading-5 font-semibold text-white">
              {count > 99 ? '99+' : count}
            </span>
          )}
        </Link>
        <UserMenu />
      </div>
    </header>
  )
}
