import { createBrowserRouter } from 'react-router'
import { PortalPage } from '../features/portal/pages/PortalPage'
import { ReportDetailPage } from '../features/portal/pages/ReportDetailPage'
import { ReportsPage } from '../features/portal/pages/ReportsPage'
import { RequirePatient } from '../features/portal/RequirePatient'
import { StaffPage } from '../features/staff/pages/StaffPage'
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
        path: 'portal/reports',
        element: (
          <RequirePatient>
            <ReportsPage />
          </RequirePatient>
        ),
      },
      {
        path: 'portal/reports/:id',
        element: (
          <RequirePatient>
            <ReportDetailPage />
          </RequirePatient>
        ),
      },
      { path: 'staff', element: <StaffPage /> },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
])
