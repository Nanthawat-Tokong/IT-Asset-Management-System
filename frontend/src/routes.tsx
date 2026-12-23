import type { RouteObject } from 'react-router'
import { RequireAuth } from './auth/RequireAuth'
import { RequireRole } from './auth/RequireRole'
import { NotFoundPage } from './components/NotFoundPage'
import { RouteError } from './components/RouteError'
import { LoginPage } from './features/auth/LoginPage'
import { AppLayout } from './layout/AppLayout'
import { HomeRedirect } from './layout/HomeRedirect'

// Every page below is loaded the first time its route is opened, so each one ships as its own chunk
// and the first download stays small. Login, the layout and the redirects stay in the main bundle.
export const routes: RouteObject[] = [
  {
    errorElement: <RouteError />,
    children: [
      { path: '/login', element: <LoginPage /> },
      {
        element: <RequireAuth />,
        children: [
          {
            path: '/change-password',
            lazy: () => import('./features/auth/ChangePasswordPage').then((m) => ({ Component: m.ChangePasswordPage })),
          },
          {
            element: <AppLayout />,
            children: [
              {
                errorElement: <RouteError />,
                children: [
                  { path: '/', element: <HomeRedirect /> },
                  { path: '/me', lazy: () => import('./features/me/MyAssetsPage').then((m) => ({ Component: m.MyAssetsPage })) },
                  {
                    path: '/account',
                    lazy: () => import('./features/account/AccountPage').then((m) => ({ Component: m.AccountPage })),
                  },
                  {
                    path: '/notifications',
                    lazy: () => import('./features/notifications/NotificationsPage').then((m) => ({ Component: m.NotificationsPage })),
                  },
                  {
                    path: '/a/:code',
                    lazy: () => import('./features/assets/AssetByCodeRedirect').then((m) => ({ Component: m.AssetByCodeRedirect })),
                  },
                  {
                    element: <RequireRole roles={['ADMIN', 'STAFF']} />,
                    children: [
                      {
                        path: '/dashboard',
                        lazy: () => import('./features/dashboard/DashboardPage').then((m) => ({ Component: m.DashboardPage })),
                      },
                      {
                        path: '/reports',
                        lazy: () => import('./features/reports/ReportsPage').then((m) => ({ Component: m.ReportsPage })),
                      },
                      {
                        path: '/assets',
                        lazy: () => import('./features/assets/AssetsListPage').then((m) => ({ Component: m.AssetsListPage })),
                      },
                      {
                        path: '/assets/import',
                        lazy: () => import('./features/assets/AssetImportPage').then((m) => ({ Component: m.AssetImportPage })),
                      },
                      {
                        path: '/assets/new',
                        lazy: () => import('./features/assets/AssetFormPage').then((m) => ({ Component: m.AssetFormPage })),
                      },
                      {
                        path: '/assets/:id',
                        lazy: () => import('./features/assets/AssetDetailPage').then((m) => ({ Component: m.AssetDetailPage })),
                      },
                      {
                        path: '/assets/:id/edit',
                        lazy: () => import('./features/assets/AssetFormPage').then((m) => ({ Component: m.AssetFormPage })),
                      },
                      {
                        path: '/loans',
                        lazy: () => import('./features/loans/LoanQueuePage').then((m) => ({ Component: m.LoanQueuePage })),
                      },
                      {
                        path: '/maintenance',
                        lazy: () =>
                          import('./features/maintenance/MaintenanceQueuePage').then((m) => ({ Component: m.MaintenanceQueuePage })),
                      },
                      {
                        path: '/stock-counts',
                        lazy: () => import('./features/stockcount/StockCountListPage').then((m) => ({ Component: m.StockCountListPage })),
                      },
                      {
                        path: '/stock-counts/:id',
                        lazy: () =>
                          import('./features/stockcount/StockCountDetailPage').then((m) => ({ Component: m.StockCountDetailPage })),
                      },
                      {
                        path: '/stock-counts/:id/scan',
                        lazy: () => import('./features/stockcount/StockCountScanPage').then((m) => ({ Component: m.StockCountScanPage })),
                      },
                      {
                        path: '/master/departments',
                        lazy: () => import('./features/masterdata/DepartmentsPage').then((m) => ({ Component: m.DepartmentsPage })),
                      },
                      {
                        path: '/master/locations',
                        lazy: () => import('./features/masterdata/LocationsPage').then((m) => ({ Component: m.LocationsPage })),
                      },
                      {
                        path: '/master/categories',
                        lazy: () => import('./features/masterdata/CategoriesPage').then((m) => ({ Component: m.CategoriesPage })),
                      },
                      {
                        path: '/master/vendors',
                        lazy: () => import('./features/masterdata/VendorsPage').then((m) => ({ Component: m.VendorsPage })),
                      },
                      {
                        path: '/master/contracts',
                        lazy: () => import('./features/masterdata/ContractsPage').then((m) => ({ Component: m.ContractsPage })),
                      },
                    ],
                  },
                  {
                    element: <RequireRole roles={['ADMIN']} />,
                    children: [
                      { path: '/admin/users', lazy: () => import('./features/users/UsersPage').then((m) => ({ Component: m.UsersPage })) },
                      {
                        path: '/admin/audit',
                        lazy: () => import('./features/audit/AuditLogPage').then((m) => ({ Component: m.AuditLogPage })),
                      },
                      {
                        path: '/admin/settings',
                        lazy: () => import('./features/settings/SettingsPage').then((m) => ({ Component: m.SettingsPage })),
                      },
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
