import { Navigate, type RouteObject } from 'react-router'
import { RequireAuth } from './auth/RequireAuth'
import { RequireRole } from './auth/RequireRole'
import { useAuth } from './auth/useAuth'
import { NotFoundPage } from './components/NotFoundPage'
import { RouteError } from './components/RouteError'
import { AssetByCodeRedirect } from './features/assets/AssetByCodeRedirect'
import { AssetDetailPage } from './features/assets/AssetDetailPage'
import { AssetFormPage } from './features/assets/AssetFormPage'
import { AssetsListPage } from './features/assets/AssetsListPage'
import { AuditLogPage } from './features/audit/AuditLogPage'
import { SettingsPage } from './features/settings/SettingsPage'
import { ChangePasswordPage } from './features/auth/ChangePasswordPage'
import { LoginPage } from './features/auth/LoginPage'
import { CategoriesPage } from './features/masterdata/CategoriesPage'
import { ContractsPage } from './features/masterdata/ContractsPage'
import { DepartmentsPage } from './features/masterdata/DepartmentsPage'
import { LocationsPage } from './features/masterdata/LocationsPage'
import { VendorsPage } from './features/masterdata/VendorsPage'
import { LoanQueuePage } from './features/loans/LoanQueuePage'
import { MaintenanceQueuePage } from './features/maintenance/MaintenanceQueuePage'
import { DashboardPage } from './features/dashboard/DashboardPage'
import { ReportsPage } from './features/reports/ReportsPage'
import { NotificationsPage } from './features/notifications/NotificationsPage'
import { MyAssetsPage } from './features/me/MyAssetsPage'
import { StockCountDetailPage } from './features/stockcount/StockCountDetailPage'
import { StockCountListPage } from './features/stockcount/StockCountListPage'
import { StockCountScanPage } from './features/stockcount/StockCountScanPage'
import { UsersPage } from './features/users/UsersPage'
import { AppLayout } from './layout/AppLayout'
import { homePathFor } from './layout/nav'

function HomeRedirect() {
  const { user } = useAuth()
  return <Navigate to={user ? homePathFor(user.role) : '/login'} replace />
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
                  { path: '/me', element: <MyAssetsPage /> },
                  { path: '/notifications', element: <NotificationsPage /> },
                  { path: '/a/:code', element: <AssetByCodeRedirect /> },
                  {
                    element: <RequireRole roles={['ADMIN', 'STAFF']} />,
                    children: [
                      { path: '/dashboard', element: <DashboardPage /> },
                      { path: '/reports', element: <ReportsPage /> },
                      { path: '/assets', element: <AssetsListPage /> },
                      { path: '/assets/new', element: <AssetFormPage /> },
                      { path: '/assets/:id', element: <AssetDetailPage /> },
                      { path: '/assets/:id/edit', element: <AssetFormPage /> },
                      { path: '/loans', element: <LoanQueuePage /> },
                      { path: '/maintenance', element: <MaintenanceQueuePage /> },
                      { path: '/stock-counts', element: <StockCountListPage /> },
                      { path: '/stock-counts/:id', element: <StockCountDetailPage /> },
                      { path: '/stock-counts/:id/scan', element: <StockCountScanPage /> },
                      { path: '/master/departments', element: <DepartmentsPage /> },
                      { path: '/master/locations', element: <LocationsPage /> },
                      { path: '/master/categories', element: <CategoriesPage /> },
                      { path: '/master/vendors', element: <VendorsPage /> },
                      { path: '/master/contracts', element: <ContractsPage /> },
                    ],
                  },
                  {
                    element: <RequireRole roles={['ADMIN']} />,
                    children: [
                      { path: '/admin/users', element: <UsersPage /> },
                      { path: '/admin/audit', element: <AuditLogPage /> },
                      { path: '/admin/settings', element: <SettingsPage /> },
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
