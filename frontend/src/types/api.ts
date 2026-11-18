export type Role = 'ADMIN' | 'STAFF' | 'USER'

export interface AuthUser {
  id: string
  username: string
  fullName: string
  role: Role
  mustChangePassword: boolean
}

export interface AuthResponse {
  accessToken: string
  expiresAt: string
  user: AuthUser
}

export interface Paged<T> {
  items: T[]
  page: number
  pageSize: number
  total: number
}

export interface ProblemDetails {
  status?: number
  title?: string
  detail?: string
  errors?: Record<string, string[]>
  traceId?: string
  code?: string
}
