import { Outlet } from 'react-router'
import { ForbiddenPage } from '../components/ForbiddenPage'
import type { Role } from '../types/api'
import { useAuth } from './useAuth'

export function RequireRole({ roles }: { roles: Role[] }) {
  const { user } = useAuth()
  return user && roles.includes(user.role) ? <Outlet /> : <ForbiddenPage />
}
