import React from 'react'
import { NavLink, useNavigate } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { ROUTES } from '../../config/routes'
import { useAuthStore } from '../../store/authStore'

interface NavItem {
  key: string
  icon: string
  path: string
  roles?: string[]
}

const NAV_ITEMS: NavItem[] = [
  { key: 'dashboard',      icon: 'grid_view',      path: ROUTES.DASHBOARD },
  { key: 'employees',      icon: 'badge',           path: ROUTES.EMPLOYEES },
  { key: 'payroll',        icon: 'payments',        path: ROUTES.PAYROLL },
  { key: 'leaves',         icon: 'event_available', path: ROUTES.LEAVES },
  { key: 'attendance',     icon: 'fingerprint',     path: ROUTES.ATTENDANCE },
  { key: 'socialSecurity', icon: 'account_balance', path: ROUTES.SSC },
  { key: 'taxSettings',    icon: 'receipt_long',    path: ROUTES.TAX_SETTINGS },
  { key: 'reports',        icon: 'bar_chart',       path: ROUTES.REPORTS },
  { key: 'departments',    icon: 'corporate_fare',  path: ROUTES.DEPARTMENTS },
]

export function SideNav() {
  const { t } = useTranslation()
  const { user, logout } = useAuthStore()
  const navigate = useNavigate()

  const handleLogout = () => {
    logout()
    navigate(ROUTES.LOGIN)
  }

  return (
    <aside className="w-65 flex-shrink-0 bg-white border-e border-outline-variant/30 flex flex-col h-full">
      {/* Brand */}
      <div className="px-4 py-5 border-b border-outline-variant/20">
        <div className="flex items-center gap-3">
          <div className="w-9 h-9 rounded-xl bg-primary-container flex items-center justify-center flex-shrink-0">
            <span className="text-white font-bold text-base">P</span>
          </div>
          <div className="min-w-0">
            <p className="font-bold text-on-surface text-sm leading-tight">{user?.displayName ?? 'HR Admin'}</p>
            <p className="text-xs text-on-surface-variant truncate">{user?.email ?? ''}</p>
          </div>
        </div>
      </div>

      {/* Nav items */}
      <nav className="flex-1 px-3 py-4 overflow-y-auto space-y-0.5">
        {NAV_ITEMS.map((item) => (
          <NavLink
            key={item.key}
            to={item.path}
            end={item.path === ROUTES.DASHBOARD}
            className={({ isActive }) => `sidebar-link${isActive ? ' active' : ''}`}
          >
            <span className="material-symbols-outlined text-xl flex-shrink-0">{item.icon}</span>
            <span className="truncate">{t(`nav.${item.key}`)}</span>
          </NavLink>
        ))}
      </nav>

      {/* Bottom */}
      <div className="px-3 py-3 border-t border-outline-variant/20 space-y-0.5">
        <NavLink
          to={ROUTES.SETTINGS}
          className={({ isActive }) => `sidebar-link${isActive ? ' active' : ''}`}
        >
          <span className="material-symbols-outlined text-xl">settings</span>
          <span>{t('nav.settings')}</span>
        </NavLink>
        <button onClick={handleLogout} className="sidebar-link w-full text-start rtl:text-end">
          <span className="material-symbols-outlined text-xl">logout</span>
          <span>{t('nav.logout')}</span>
        </button>
      </div>
    </aside>
  )
}
