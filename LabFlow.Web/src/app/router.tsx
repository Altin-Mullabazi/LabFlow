import { createBrowserRouter } from 'react-router'
import { PortalPage } from '../features/portal/pages/PortalPage'
import { HistoryPage } from '../features/portal/pages/HistoryPage'
import { OverviewPage } from '../features/portal/pages/OverviewPage'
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
import { MyWorklistPage } from '../features/staff/processing/pages/MyWorklistPage'
import { RecordResultPage } from '../features/staff/processing/pages/RecordResultPage'
import { StaffWorklistsPage } from '../features/staff/processing/pages/StaffWorklistsPage'
import { ValidationPage } from '../features/staff/processing/pages/ValidationPage'
import { StaffRoles } from '../features/staff/roles'
import { EmployeeDetailPage } from '../features/staff/employees/pages/EmployeeDetailPage'
import { EmployeesPage } from '../features/staff/employees/pages/EmployeesPage'
import { NewEmployeePage } from '../features/staff/employees/pages/NewEmployeePage'
import { AccountPage } from '../features/staff/pages/AccountPage'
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
      { path: 'portal/login', element: <PortalPage /> },
      {
        path: 'portal',
        element: (
          <RequirePatient>
            <PortalShell />
          </RequirePatient>
        ),
        children: [
          { index: true, element: <OverviewPage /> },
          { path: 'reports', element: <ReportsPage /> },
          { path: 'reports/:id', element: <ReportDetailPage /> },
          { path: 'requests', element: <RequestsPage /> },
          { path: 'history', element: <HistoryPage /> },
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
          {
            path: 'worklist',
            element: (
              <RequireStaff allowedRoles={[StaffRoles.Technician]}>
                <MyWorklistPage />
              </RequireStaff>
            ),
          },
          {
            path: 'processes/:id/result',
            element: (
              <RequireStaff allowedRoles={[StaffRoles.Technician]}>
                <RecordResultPage />
              </RequireStaff>
            ),
          },
          {
            path: 'validation',
            element: (
              <RequireStaff allowedRoles={[StaffRoles.Technician]}>
                <ValidationPage />
              </RequireStaff>
            ),
          },
          {
            path: 'employees',
            element: (
              <RequireStaff allowedRoles={[StaffRoles.Administrator]}>
                <EmployeesPage />
              </RequireStaff>
            ),
          },
          {
            path: 'employees/new',
            element: (
              <RequireStaff allowedRoles={[StaffRoles.Administrator]}>
                <NewEmployeePage />
              </RequireStaff>
            ),
          },
          {
            path: 'employees/:id',
            element: (
              <RequireStaff allowedRoles={[StaffRoles.Administrator]}>
                <EmployeeDetailPage />
              </RequireStaff>
            ),
          },
          { path: 'account', element: <AccountPage /> },
          {
            path: 'worklists',
            element: (
              <RequireStaff allowedRoles={[StaffRoles.LabEmployee, StaffRoles.Administrator]}>
                <StaffWorklistsPage />
              </RequireStaff>
            ),
          },
          { path: '*', element: <NotFoundPage /> },
        ],
      },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
])
