import { Navigate, type RouteObject } from 'react-router'
import { RequireAuth } from './auth/RequireAuth'
import { RequireRole } from './auth/RequireRole'
import { useAuth } from './auth/useAuth'
import { NotFoundPage } from './components/NotFoundPage'
import { PageHeader } from './components/PageHeader'
import { RouteError } from './components/RouteError'
import { ChangePasswordPage } from './features/auth/ChangePasswordPage'
import { LoginPage } from './features/auth/LoginPage'
import { AppLayout } from './layout/AppLayout'
import { homePathFor } from './layout/nav'

function HomeRedirect() {
  const { user } = useAuth()
  return <Navigate to={user ? homePathFor(user.role) : '/login'} replace />
}

function Placeholder({ title }: { title: string }) {
  return <PageHeader title={title} />
}

export const routes: RouteObject[] = [
  {
    errorElement: <RouteError />,
    children: [
      { path: '/login', element: <LoginPage /> },
      {
        element: <RequireAuth />,
        children: [
          { path: '/change-password', element: <ChangePasswordPage /> },
          {
            element: <AppLayout />,
            children: [
              {
                errorElement: <RouteError />,
                children: [
                  { path: '/', element: <HomeRedirect /> },
                  { path: '/me', element: <Placeholder title="ทรัพย์สินของฉัน" /> },
                  { path: '/a/:code', element: <Placeholder title="ทรัพย์สิน" /> },
                  {
                    element: <RequireRole roles={['ADMIN', 'STAFF']} />,
                    children: [
                      { path: '/assets', element: <Placeholder title="ทรัพย์สิน" /> },
                      { path: '/assets/new', element: <Placeholder title="เพิ่มทรัพย์สิน" /> },
                      { path: '/assets/:id', element: <Placeholder title="รายละเอียดทรัพย์สิน" /> },
                      { path: '/assets/:id/edit', element: <Placeholder title="แก้ไขทรัพย์สิน" /> },
                      { path: '/master/departments', element: <Placeholder title="หน่วยงาน" /> },
                      { path: '/master/locations', element: <Placeholder title="สถานที่" /> },
                      { path: '/master/categories', element: <Placeholder title="ประเภททรัพย์สิน" /> },
                      { path: '/master/vendors', element: <Placeholder title="ผู้ขาย" /> },
                      { path: '/master/contracts', element: <Placeholder title="สัญญา" /> },
                    ],
                  },
                  {
                    element: <RequireRole roles={['ADMIN']} />,
                    children: [
                      { path: '/admin/users', element: <Placeholder title="ผู้ใช้งาน" /> },
                      { path: '/admin/audit', element: <Placeholder title="ประวัติการใช้งานระบบ" /> },
                    ],
                  },
                  { path: '*', element: <NotFoundPage /> },
                ],
              },
            ],
          },
        ],
      },
    ],
  },
]
