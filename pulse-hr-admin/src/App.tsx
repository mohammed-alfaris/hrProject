import React, { useEffect } from 'react'
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom'
import { useAuthStore } from './store/authStore'
import { useUiStore } from './store/uiStore'
import i18n from './i18n'
import { AppShell } from './components/layout/AppShell'
import { LoginPage } from './features/auth/pages/LoginPage'
import { DashboardPage } from './features/dashboard/pages/DashboardPage'
import { EmployeeDirectoryPage } from './features/employees/pages/EmployeeDirectoryPage'
import { EmployeeProfilePage } from './features/employees/pages/EmployeeProfilePage'
import { EmployeeFormPage } from './features/employees/pages/EmployeeFormPage'
import { EmployeePayslipsPage } from './features/employees/pages/EmployeePayslipsPage'
import { PayrollProcessingPage } from './features/payroll/pages/PayrollProcessingPage'
import { LeaveManagementPage } from './features/leaves/pages/LeaveManagementPage'
import { AttendanceLogsPage } from './features/attendance/pages/AttendanceLogsPage'
import { SocialSecurityPage } from './features/ssc/pages/SocialSecurityPage'
import { TaxSettingsPage } from './features/taxSettings/pages/TaxSettingsPage'
import { ReportsPage } from './features/reports/pages/ReportsPage'
import { DepartmentsPage } from './features/departments/pages/DepartmentsPage'

function ProtectedRoute({ children }: { children: React.ReactNode }) {
  const { isAuthenticated } = useAuthStore()
  return isAuthenticated ? <>{children}</> : <Navigate to="/login" replace />
}

export default function App() {
  const { language, dir } = useUiStore()

  useEffect(() => {
    document.documentElement.dir = dir
    document.documentElement.lang = language
    i18n.changeLanguage(language)
  }, [language, dir])

  return (
    <BrowserRouter>
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route
          path="/"
          element={
            <ProtectedRoute>
              <AppShell />
            </ProtectedRoute>
          }
        >
          <Route index element={<DashboardPage />} />
          <Route path="employees" element={<EmployeeDirectoryPage />} />
          <Route path="employees/new" element={<EmployeeFormPage />} />
          <Route path="employees/:id" element={<EmployeeProfilePage />} />
          <Route path="employees/:id/edit" element={<EmployeeFormPage />} />
          <Route path="employees/:id/payslips" element={<EmployeePayslipsPage />} />
          <Route path="payroll" element={<PayrollProcessingPage />} />
          <Route path="leaves" element={<LeaveManagementPage />} />
          <Route path="attendance" element={<AttendanceLogsPage />} />
          <Route path="ssc" element={<SocialSecurityPage />} />
          <Route path="tax-settings" element={<TaxSettingsPage />} />
          <Route path="reports" element={<ReportsPage />} />
          <Route path="departments" element={<DepartmentsPage />} />
          <Route path="settings" element={<DashboardPage />} />
        </Route>
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </BrowserRouter>
  )
}
