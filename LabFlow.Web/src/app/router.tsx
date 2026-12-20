import { createBrowserRouter } from 'react-router'
import { PortalPage } from '../features/portal/pages/PortalPage'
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
      { path: 'staff', element: <StaffPage /> },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
])
