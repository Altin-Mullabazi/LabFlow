import { createBrowserRouter } from 'react-router'
import { PortalPage } from '../features/portal/pages/PortalPage'
import { ReportDetailPage } from '../features/portal/pages/ReportDetailPage'
import { ReportsPage } from '../features/portal/pages/ReportsPage'
import { RequestsPage } from '../features/portal/pages/RequestsPage'
import { PortalShell } from '../features/portal/PortalShell'
import { RequirePatient } from '../features/portal/RequirePatient'
import { StaffLoginPage } from '../features/staff/pages/StaffLoginPage'
import { StaffPage } from '../features/staff/pages/StaffPage'
import { NewSamplePage } from '../features/staff/samples/pages/NewSamplePage'
import { SampleDetailPage } from '../features/staff/samples/pages/SampleDetailPage'
import { SampleLabelPage } from '../features/staff/samples/pages/SampleLabelPage'
import { SamplesPage } from '../features/staff/samples/pages/SamplesPage'
import { sampleRoles } from '../features/staff/samples/roles'
import { RequireStaff } from '../features/staff/RequireStaff'
import { StaffLayout } from '../features/staff/StaffLayout'
import { Layout } from '../shared/layout/Layout'
import { HomePage } from './pages/HomePage'
import { NotFoundPage } from './pages/NotFoundPage'

export const router = createBrowserRouter([
  // The printable label is outside the site layout: no header, navigation or footer.
  {
    path: '/staff/samples/:id/label',
    element: (
      <RequireStaff>
        <SampleLabelPage />
      </RequireStaff>
    ),
  },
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
          { path: 'samples', element: <SamplesPage /> },
          {
            path: 'samples/new',
            element: (
              <RequireStaff allowedRoles={sampleRoles.register}>
                <NewSamplePage />
              </RequireStaff>
            ),
          },
          { path: 'samples/:id', element: <SampleDetailPage /> },
          { path: '*', element: <NotFoundPage /> },
        ],
      },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
])
