import { Navigate } from 'react-router'
import { useAuth } from '../auth/useAuth'
import { homePathFor } from './nav'

export function HomeRedirect() {
  const { user } = useAuth()
  return <Navigate to={user ? homePathFor(user.role) : '/login'} replace />
}
