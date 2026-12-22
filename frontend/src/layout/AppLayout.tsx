import { useState } from 'react'
import { Link, NavLink, Outlet } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { secondaryButton } from '../components/styles'
import { roleLabel } from '../lib/labels'
import { useUnreadCount } from '../features/notifications/api'
import { Copyright } from '../components/Copyright'
import { visibleNav, type NavItem } from './nav'

function groupItems(items: NavItem[]): [string | undefined, NavItem[]][] {
  const groups = new Map<string | undefined, NavItem[]>()
  for (const item of items) {
    groups.set(item.group, [...(groups.get(item.group) ?? []), item])
  }
  return [...groups.entries()]
}

export function AppLayout() {
  const { user, logout } = useAuth()
  const unread = useUnreadCount()
  const [menuOpen, setMenuOpen] = useState(false)
  if (!user) return null

  return (
    <div className="min-h-screen bg-slate-50 font-sans text-slate-900 md:flex">
      <aside
        className={`${menuOpen ? 'block' : 'hidden'} w-full shrink-0 border-b border-slate-200 bg-white md:block md:min-h-screen md:w-60 md:border-r md:border-b-0`}
      >
        <div className="hidden border-b border-slate-200 px-4 py-4 font-semibold md:block">ระบบจัดการครุภัณฑ์ไอที</div>
        <nav aria-label="เมนูหลัก" className="space-y-4 p-3">
          {groupItems(visibleNav(user.role)).map(([group, items]) => (
            <div key={group ?? 'main'}>
              {group && <p className="mb-1 px-3 text-xs font-semibold text-slate-500">{group}</p>}
              {items.map((item) => (
                <NavLink
                  key={item.to}
                  to={item.to}
                  onClick={() => setMenuOpen(false)}
                  className={({ isActive }) =>
                    `block rounded-md px-3 py-2 text-sm ${isActive ? 'bg-blue-50 font-semibold text-blue-800' : 'text-slate-700 hover:bg-slate-100'}`
                  }
                >
                  {item.label}
                </NavLink>
              ))}
            </div>
          ))}
        </nav>
      </aside>

      <div className="min-w-0 flex-1">
        <header className="flex items-center justify-between gap-3 border-b border-slate-200 bg-white px-4 py-3">
          <button
            type="button"
            className={`${secondaryButton} md:hidden`}
            aria-expanded={menuOpen}
            onClick={() => setMenuOpen((open) => !open)}
          >
            เมนู
          </button>
          <div className="ml-auto flex items-center gap-3">
            <Link to="/notifications" className={secondaryButton} aria-label={`การแจ้งเตือน (ยังไม่อ่าน ${unread.data?.count ?? 0})`}>
              แจ้งเตือน
              {(unread.data?.count ?? 0) > 0 && (
                <span className="ml-1 rounded-full bg-red-600 px-1.5 text-xs text-white">{unread.data?.count}</span>
              )}
            </Link>
            <div className="text-right text-sm">
              <p className="font-semibold">{user.fullName}</p>
              <p className="text-xs text-slate-500">{roleLabel[user.role]}</p>
            </div>
            <button type="button" className={secondaryButton} onClick={() => void logout()}>
              ออกจากระบบ
            </button>
          </div>
        </header>
        <main className="p-4 md:p-6">
          <Outlet />
        </main>
        <Copyright />
      </div>
    </div>
  )
}
