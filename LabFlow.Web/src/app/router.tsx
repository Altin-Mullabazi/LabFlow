import { createBrowserRouter } from 'react-router'
import { PortalPage } from '../features/portal/pages/PortalPage'
import { ReportDetailPage } from '../features/portal/pages/ReportDetailPage'
import { ReportsPage } from '../features/portal/pages/ReportsPage'
import { RequestsPage } from '../features/portal/pages/RequestsPage'
import { PortalShell } from '../features/portal/PortalShell'
import { RequirePatient } from '../features/portal/RequirePatient'
import { StaffLoginPage } from '../features/staff/pages/StaffLoginPage'
import { StaffPage } from '../features/staff/pages/StaffPage'
import { RequireStaff } from '../features/staff/RequireStaff'
import { StaffLayout } from '../features/staff/StaffLayout'
import { Layout } from '../shared/layout/Layout'
import { HomePage } from './pages/HomePage'
import { NotFoundPage } from './pages/NotFoundPage'

export const router = createBrowserRouter([
  {
    path: '/',
    element: <Layout />,
    children: [
      { index: true, element: <HomePage /> },
      { path: 'portal', element: <PortalPage /> },
      {
        path: 'portal',
        element: (
          <RequirePatient>
            <PortalShell />
          </RequirePatient>
        ),
        children: [
          { path: 'reports', element: <ReportsPage /> },
          { path: 'reports/:id', element: <ReportDetailPage /> },
          { path: 'requests', element: <RequestsPage /> },
        ],
      },
      { path: 'staff/login', element: <StaffLoginPage /> },
      {
        path: 'staff',
        element: (
          <RequireStaff>
            <StaffLayout />
          </RequireStaff>
        ),
        children: [
          { index: true, element: <StaffPage /> },
          { path: '*', element: <NotFoundPage /> },
        ],
      },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
])
