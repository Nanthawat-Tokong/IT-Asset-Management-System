import { useCallback, useState } from 'react'
import { Outlet } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { Copyright } from '../components/Copyright'
import { Sidebar } from './Sidebar'
import { TopBar } from './TopBar'

const NARROW_KEY = 'itasset.sidebar-narrow'

function savedNarrow() {
  try {
    return localStorage.getItem(NARROW_KEY) === '1'
  } catch {
    return false // storage can be blocked (private mode)
  }
}

export function AppLayout() {
  const { user } = useAuth()
  const [menuOpen, setMenuOpen] = useState(false)
  const [narrow, setNarrow] = useState(savedNarrow)
  const closeMenu = useCallback(() => setMenuOpen(false), [])
  const toggleNarrow = useCallback(() => {
    setNarrow((value) => {
      try {
        if (value) localStorage.removeItem(NARROW_KEY)
        else localStorage.setItem(NARROW_KEY, '1')
      } catch {
        // Not saved; the choice still holds until the page reloads.
      }
      return !value
    })
  }, [])
  if (!user) return null

  return (
    <div className="min-h-screen bg-gray-50 font-sans text-gray-800">
      <Sidebar open={menuOpen} onClose={closeMenu} narrow={narrow} onToggleNarrow={toggleNarrow} />
      <div
        className={`flex min-h-screen min-w-0 flex-col transition-[padding] duration-300 ${narrow ? 'lg:pl-20' : 'lg:pl-[290px]'}`}
      >
        <TopBar menuOpen={menuOpen} onMenu={() => setMenuOpen((open) => !open)} />
        <main className="mx-auto w-full max-w-screen-2xl min-w-0 flex-1 p-4 md:p-6">
          <Outlet />
        </main>
        <Copyright />
      </div>
    </div>
  )
}
