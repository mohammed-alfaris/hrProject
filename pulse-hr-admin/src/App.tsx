import React, { useEffect } from 'react'
import { BrowserRouter, Routes, Route, Navigate } from 'react-router-dom'
import { useAuthStore } from './store/authStore'
import { useUiStore } from './store/uiStore'
import i18n from './i18n'
import { AppShell } from './components/layout/AppShell'
import { LoginPage } from './features/auth/pages/LoginPage'
import { ForgotPasswordPage } from './features/auth/pages/ForgotPasswordPage'
import { ResetPasswordPage } from './features/auth/pages/ResetPasswordPage'
import { NoAdminAccessPage } from './features/auth/pages/NoAdminAccessPage'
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
import { UsersPage } from './features/users/pages/UsersPage'
import { KioskPage } from './features/kiosk/pages/KioskPage'
import { SendNotificationPage } from './features/notifications/pages/SendNotificationPage'
import { PrivacyPolicyPage } from './features/legal/pages/PrivacyPolicyPage'

// Roles allowed into the admin web at all. Employees + Managers don't have admin access here —
// they use the mobile app. They land on /no-admin-access after logging in.
const ADMIN_WEB_ROLES = ['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin'] as const

function ProtectedRoute({ children }: { children: React.ReactNode }) {
  const { isAuthenticated, user } = useAuthStore()
  if (!isAuthenticated) return <Navigate to="/login" replace />
  if (!user || !(ADMIN_WEB_ROLES as readonly string[]).includes(user.role)) {
    return <Navigate to="/no-admin-access" replace />
  }
  return <>{children}</>
}

/**
 * Restricts a route to a set of roles. Logged-in users without one of the allowed roles
 * are redirected to the dashboard. Unauthenticated users go to /login.
 */
function RoleRoute({ allow, children }: { allow: Array<'SuperAdmin' | 'HRAdmin' | 'Manager' | 'Employee' | 'ReadOnlyAdmin'>; children: React.ReactNode }) {
  const { isAuthenticated, user } = useAuthStore()
  if (!isAuthenticated) return <Navigate to="/login" replace />
  if (!user || !allow.includes(user.role)) return <Navigate to="/" replace />
  return <>{children}</>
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
        <Route path="/forgot-password" element={<ForgotPasswordPage />} />
        <Route path="/reset-password" element={<ResetPasswordPage />} />
        <Route path="/no-admin-access" element={<NoAdminAccessPage />} />
        {/* Kiosk page — full-screen, no AppShell wrapper. PUBLIC — the entrance
            display must stay open indefinitely without an HR session. The data
            it shows (branch list + a 60s single-use QR token) is non-sensitive;
            the scan endpoint that mobile hits still enforces auth + geofence. */}
        <Route path="/kiosk" element={<KioskPage />} />
        {/* Public — required URL for App Store + Play Store listings. */}
        <Route path="/privacy" element={<PrivacyPolicyPage />} />
        <Route
          path="/"
          element={
            <ProtectedRoute>
              <AppShell />
            </ProtectedRoute>
          }
        >
          {/*
            ReadOnlyAdmin is in every "allow" list — they can browse every admin page.
            The API enforces read-only at the controller level, so any mutation they trigger
            (e.g. via an action button that slipped through) returns 403.
          */}
          <Route index element={<DashboardPage />} />
          <Route path="employees" element={<EmployeeDirectoryPage />} />
          <Route path="employees/new" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin']}><EmployeeFormPage /></RoleRoute>} />
          <Route path="employees/:id" element={<EmployeeProfilePage />} />
          <Route path="employees/:id/edit" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin']}><EmployeeFormPage /></RoleRoute>} />
          <Route path="employees/:id/payslips" element={<EmployeePayslipsPage />} />
          <Route path="payroll" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin']}><PayrollProcessingPage /></RoleRoute>} />
          <Route path="leaves" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin', 'Manager']}><LeaveManagementPage /></RoleRoute>} />
          <Route path="attendance" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin', 'Manager']}><AttendanceLogsPage /></RoleRoute>} />
          <Route path="ssc" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin']}><SocialSecurityPage /></RoleRoute>} />
          <Route path="tax-settings" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin']}><TaxSettingsPage /></RoleRoute>} />
          <Route path="reports" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin']}><ReportsPage /></RoleRoute>} />
          <Route path="departments" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin']}><DepartmentsPage /></RoleRoute>} />
          <Route path="users" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin']}><UsersPage /></RoleRoute>} />
          <Route path="notifications" element={<RoleRoute allow={['SuperAdmin', 'HRAdmin']}><SendNotificationPage /></RoleRoute>} />
          <Route path="settings" element={<DashboardPage />} />
        </Route>
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </BrowserRouter>
  )
}
