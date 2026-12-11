import { StrictMode, type ReactNode } from 'react'
import { createRoot } from 'react-dom/client'
import { createBrowserRouter, RouterProvider } from 'react-router'
import type { Permission } from './api/types'
import { AppProvider } from './components/AppContext'
import { AuthProvider } from './components/AuthContext'
import Layout, { RequirePerm } from './components/Layout'
import AccountPage from './pages/AccountPage'
import BillingPage from './pages/BillingPage'
import DashboardPage from './pages/DashboardPage'
import DocumentationPage from './pages/DocumentationPage'
import InvoicePage from './pages/InvoicePage'
import LoginPage from './pages/LoginPage'
import MasterDataPage from './pages/MasterDataPage'
import NotFoundPage from './pages/NotFoundPage'
import PortalPage from './pages/PortalPage'
import ReimbursementsPage from './pages/ReimbursementsPage'
import { StockLedgerReport, StockPositionReport, WeightVarianceReport } from './pages/ReportsPage'
import StockPage from './pages/StockPage'
import TariffsPage from './pages/TariffsPage'
import UsersPage from './pages/UsersPage'
import VesselPnlPage from './pages/VesselPnlPage'
import WeighbridgePage from './pages/WeighbridgePage'
import './index.css'

const guard = (perm: Permission, page: ReactNode) => <RequirePerm perm={perm}>{page}</RequirePerm>

const router = createBrowserRouter([
  { path: '/login', element: <LoginPage /> },
  {
    path: '/',
    element: <Layout />,
    children: [
      { index: true, element: guard('Staff', <DashboardPage />) },
      { path: 'documentation', element: guard('Staff', <DocumentationPage />) },
      { path: 'weighbridge', element: guard('Staff', <WeighbridgePage />) },
      { path: 'stock', element: guard('Staff', <StockPage />) },
      { path: 'billing', element: guard('Staff', <BillingPage />) },
      { path: 'billing/reimbursements', element: guard('Staff', <ReimbursementsPage />) },
      { path: 'vessel-pl', element: guard('Staff', <VesselPnlPage />) },
      { path: 'reports', element: guard('Staff', <StockPositionReport />) },
      { path: 'reports/stock-ledger', element: guard('Staff', <StockLedgerReport />) },
      { path: 'reports/weight-variance', element: guard('Staff', <WeightVarianceReport />) },
      { path: 'portal', element: guard('ViewPortal', <PortalPage />) },
      { path: 'invoices/:invoiceNo', element: guard('ViewPortal', <InvoicePage />) },
      { path: 'tariffs', element: guard('Staff', <TariffsPage />) },
      { path: 'master-data', element: guard('Staff', <MasterDataPage />) },
      { path: 'users', element: guard('ManageUsers', <UsersPage />) },
      { path: 'account', element: <AccountPage /> },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
])

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <AppProvider>
      <AuthProvider>
        <RouterProvider router={router} />
      </AuthProvider>
    </AppProvider>
  </StrictMode>,
)
