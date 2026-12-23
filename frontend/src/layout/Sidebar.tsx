import { useEffect, useState } from 'react'
import { Link, NavLink, useLocation } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { Icon } from '../components/icons'
import { homePathFor, visibleNav, type NavItem } from './nav'

export const SIDEBAR_ID = 'app-sidebar'

function groupItems(items: NavItem[]): [string | undefined, NavItem[]][] {
  const groups = new Map<string | undefined, NavItem[]>()
  for (const item of items) groups.set(item.group, [...(groups.get(item.group) ?? []), item])
  return [...groups.entries()]
}

function isCurrent(pathname: string, to: string) {
  return pathname === to || pathname.startsWith(`${to}/`)
}

const itemClass = (isActive: boolean, narrow: boolean) =>
  `flex items-center gap-3 rounded-lg px-3 py-2.5 text-sm font-medium transition-colors ${narrow ? 'lg:justify-center' : ''} ${
    isActive ? 'bg-brand-50 text-brand-500' : 'text-gray-700 hover:bg-gray-100 hover:text-gray-900'
  }`

type MenuProps = { onClose: () => void; narrow: boolean }

function MenuLink({ item, onClose, narrow }: MenuProps & { item: NavItem }) {
  return (
    <NavLink
      to={item.to}
      onClick={onClose}
      title={narrow ? item.label : undefined}
      className={({ isActive }) => itemClass(isActive, narrow)}
    >
      {({ isActive }) => (
        <>
          <Icon name={item.icon} className={`h-5 w-5 shrink-0 ${isActive ? 'text-brand-500' : 'text-gray-500'}`} />
          <span className={`min-w-0 break-words ${narrow ? 'lg:sr-only' : ''}`}>{item.label}</span>
        </>
      )}
    </NavLink>
  )
}

function MenuGroup({ name, items, onClose, narrow }: MenuProps & { name: string; items: NavItem[] }) {
  const { pathname } = useLocation()
  const [open, setOpen] = useState(() => items.some((item) => isCurrent(pathname, item.to)))
  const panelId = `menu-group-${name}`
  return (
    <div>
      {/* On a narrow sidebar the group name gives way to a line, and every page in the group shows as an icon. */}
      {narrow && <hr className="mx-2 mb-3 hidden border-gray-200 lg:block" />}
      <button
        type="button"
        aria-expanded={open}
        aria-controls={panelId}
        onClick={() => setOpen((value) => !value)}
        className={`${narrow ? 'lg:hidden' : ''} flex w-full items-center justify-between rounded-lg px-3 py-2 text-xs font-semibold tracking-wide text-gray-400 uppercase hover:text-gray-600`}
      >
        {name}
        <Icon name="chevron" className={`h-4 w-4 transition-transform ${open ? 'rotate-180' : ''}`} />
      </button>
      {(open || narrow) && (
        <div id={panelId} className={`mt-1 space-y-1 ${open ? '' : 'hidden lg:block'}`}>
          {items.map((item) => (
            <MenuLink key={item.to} item={item} onClose={onClose} narrow={narrow} />
          ))}
        </div>
      )}
    </div>
  )
}

type SidebarProps = { open: boolean; onClose: () => void; narrow: boolean; onToggleNarrow: () => void }

/**
 * Fixed sidebar on wide screens, which can shrink to a strip of icons (`narrow`);
 * an off-canvas drawer with a backdrop below `lg`, always at full width.
 */
export function Sidebar({ open, onClose, narrow, onToggleNarrow }: SidebarProps) {
  const { user } = useAuth()

  useEffect(() => {
    if (!open) return
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onClose()
    }
    document.addEventListener('keydown', onKey)
    return () => document.removeEventListener('keydown', onKey)
  }, [open, onClose])

  if (!user) return null

  return (
    <>
      {open && (
        <div data-testid="menu-backdrop" aria-hidden="true" onClick={onClose} className="fixed inset-0 z-40 bg-black/50 lg:hidden" />
      )}
      <aside
        id={SIDEBAR_ID}
        data-collapsed={narrow}
        className={`fixed inset-y-0 left-0 z-50 flex w-[290px] max-w-[85vw] flex-col border-r border-gray-200 bg-surface transition-[translate,width] duration-300 lg:translate-x-0 ${
          open ? 'translate-x-0' : '-translate-x-full'
        } ${narrow ? 'lg:w-20' : ''}`}
      >
        <div className={`flex h-16 shrink-0 items-center gap-3 border-b border-gray-200 px-5 ${narrow ? 'lg:justify-center lg:px-0' : ''}`}>
          <Link
            to={homePathFor(user.role)}
            onClick={onClose}
            title={narrow ? 'ระบบจัดการครุภัณฑ์ไอที' : undefined}
            className={`-m-1 flex min-w-0 flex-1 items-center gap-3 rounded-lg p-1 hover:bg-gray-100 ${narrow ? 'lg:m-0 lg:flex-none' : ''}`}
          >
            <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-lg bg-brand-500 text-white">
              <Icon name="box" className="h-5 w-5" />
            </span>
            <span className={`min-w-0 flex-1 font-semibold text-gray-800 ${narrow ? 'lg:sr-only' : ''}`}>ระบบจัดการครุภัณฑ์ไอที</span>
          </Link>
          <button
            type="button"
            aria-label="ปิดเมนู"
            onClick={onClose}
            className="rounded-lg p-1.5 text-gray-500 hover:bg-gray-100 lg:hidden"
          >
            <Icon name="close" />
          </button>
        </div>
        <nav aria-label="เมนูหลัก" className={`flex-1 space-y-5 overflow-y-auto px-4 py-5 ${narrow ? 'lg:px-3' : ''}`}>
          {groupItems(visibleNav(user.role)).map(([group, items]) =>
            group ? (
              <MenuGroup key={group} name={group} items={items} onClose={onClose} narrow={narrow} />
            ) : (
              <div key="main" className="space-y-1">
                {items.map((item) => (
                  <MenuLink key={item.to} item={item} onClose={onClose} narrow={narrow} />
                ))}
              </div>
            ),
          )}
        </nav>
        {/* Wide screens only: the drawer below `lg` already has ☰ and ✕. */}
        <div className="hidden shrink-0 border-t border-gray-200 p-3 lg:block">
          <button
            type="button"
            aria-pressed={narrow}
            aria-label={narrow ? 'ขยายเมนู' : 'ย่อเมนู'}
            title={narrow ? 'ขยายเมนู' : 'ย่อเมนู'}
            onClick={onToggleNarrow}
            className={`flex w-full items-center gap-3 rounded-lg px-3 py-2 text-sm text-gray-500 hover:bg-gray-100 hover:text-gray-800 ${narrow ? 'justify-center' : ''}`}
          >
            <Icon name="chevron" className={`h-5 w-5 shrink-0 ${narrow ? '-rotate-90' : 'rotate-90'}`} />
            {!narrow && <span>ย่อเมนู</span>}
          </button>
        </div>
      </aside>
    </>
  )
}
