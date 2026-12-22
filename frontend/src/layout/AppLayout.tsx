import { useCallback, useState } from 'react'
import { Outlet } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { Copyright } from '../components/Copyright'
import { Sidebar } from './Sidebar'
import { TopBar } from './TopBar'

export function AppLayout() {
  const { user } = useAuth()
  const [menuOpen, setMenuOpen] = useState(false)
  const closeMenu = useCallback(() => setMenuOpen(false), [])
  if (!user) return null

  return (
    <div className="min-h-screen bg-gray-50 font-sans text-gray-800">
      <Sidebar open={menuOpen} onClose={closeMenu} />
      <div className="flex min-h-screen min-w-0 flex-col lg:pl-[290px]">
        <TopBar menuOpen={menuOpen} onMenu={() => setMenuOpen((open) => !open)} />
        <main className="mx-auto w-full max-w-screen-2xl min-w-0 flex-1 p-4 md:p-6">
          <Outlet />
        </main>
        <Copyright />
      </div>
    </div>
  )
}
