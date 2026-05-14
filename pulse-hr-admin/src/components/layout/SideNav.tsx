import { NavLink, useNavigate } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { ROUTES } from '../../config/routes'
import { useAuthStore, type UserRole } from '../../store/authStore'
import { useUiStore } from '../../store/uiStore'

interface NavItem {
  key: string
  icon: string
  path: string
  /** If unset, every authenticated user sees the item. */
  roles?: UserRole[]
}

// Read-only admins see every admin page — same nav as SuperAdmin/HRAdmin. Mutations are blocked
// by the API itself (UsersController etc. narrow [Authorize(Roles)] on POST/PUT/DELETE).
const ADMIN = ['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin'] as UserRole[]
const ADMIN_OR_MGR = ['SuperAdmin', 'HRAdmin', 'ReadOnlyAdmin', 'Manager'] as UserRole[]

const NAV_ITEMS: NavItem[] = [
  { key: 'dashboard',      icon: 'grid_view',      path: ROUTES.DASHBOARD,      roles: ADMIN },
  { key: 'employees',      icon: 'badge',           path: ROUTES.EMPLOYEES,      roles: ADMIN },
  { key: 'payroll',        icon: 'payments',        path: ROUTES.PAYROLL,        roles: ADMIN },
  { key: 'leaves',         icon: 'event_available', path: ROUTES.LEAVES,         roles: ADMIN_OR_MGR },
  { key: 'attendance',     icon: 'fingerprint',     path: ROUTES.ATTENDANCE,     roles: ADMIN_OR_MGR },
  { key: 'socialSecurity', icon: 'account_balance', path: ROUTES.SSC,            roles: ADMIN },
  { key: 'taxSettings',    icon: 'receipt_long',    path: ROUTES.TAX_SETTINGS,   roles: ADMIN },
  { key: 'reports',        icon: 'bar_chart',       path: ROUTES.REPORTS,        roles: ADMIN },
  { key: 'departments',    icon: 'corporate_fare',  path: ROUTES.DEPARTMENTS,    roles: ADMIN },
  { key: 'users',          icon: 'manage_accounts', path: ROUTES.USERS,          roles: ADMIN },
  { key: 'notifications',  icon: 'notifications',   path: ROUTES.NOTIFICATIONS,  roles: ADMIN },
]

export function SideNav() {
  const { t } = useTranslation()
  const { logout, user } = useAuthStore()
  const { sidebarOpen, toggleSidebar, dir } = useUiStore()
  const navigate = useNavigate()
  const role = user?.role
  const visibleNav = NAV_ITEMS.filter((item) => !item.roles || (role && item.roles.includes(role)))

  const handleLogout = () => {
    logout()
    navigate(ROUTES.LOGIN)
  }

  const collapsed = !sidebarOpen
  const widthCls = collapsed ? 'w-16' : 'w-65'
  // chevron points "outward" (toward content side) when expanded; inward when collapsed
  const chevronExpanded = dir === 'rtl' ? 'chevron_right' : 'chevron_left'
  const chevronCollapsed = dir === 'rtl' ? 'chevron_left' : 'chevron_right'

  return (
    <aside
      className={`${widthCls} flex-shrink-0 bg-white border-e border-outline-variant/30 flex flex-col h-full transition-[width] duration-200 relative`}
    >
      {/* Brand */}
      <div className={`${collapsed ? 'px-2' : 'px-5'} py-5 border-b border-outline-variant/20`}>
        <NavLink
          to={ROUTES.DASHBOARD}
          className={`flex items-center gap-2.5 ${collapsed ? 'justify-center' : ''}`}
          title={collapsed ? 'PulseHR' : undefined}
        >
          <img src="/logo.png" alt="PulseHR" className="w-9 h-9 flex-shrink-0 object-contain" />
          {!collapsed && <span className="font-bold text-on-surface text-base">PulseHR</span>}
        </NavLink>
      </div>

      {/* Collapse toggle — floats on the inner edge */}
      <button
        onClick={toggleSidebar}
        title={collapsed ? t('nav.expand') : t('nav.collapse')}
        className="absolute top-6 -translate-y-1/2 z-10 w-6 h-6 rounded-full bg-white border border-outline-variant/40 shadow-level-1 flex items-center justify-center text-on-surface-variant hover:text-on-surface hover:bg-surface-container transition-colors"
        style={dir === 'rtl' ? { left: -12 } : { right: -12 }}
      >
        <span className="material-symbols-outlined text-base">
          {collapsed ? chevronCollapsed : chevronExpanded}
        </span>
      </button>

      {/* Nav items */}
      <nav className={`flex-1 ${collapsed ? 'px-2' : 'px-3'} py-4 overflow-y-auto space-y-0.5`}>
        {visibleNav.map((item) => (
          <NavLink
            key={item.key}
            to={item.path}
            end={item.path === ROUTES.DASHBOARD}
            title={collapsed ? t(`nav.${item.key}`) : undefined}
            className={({ isActive }) =>
              `sidebar-link${isActive ? ' active' : ''}${collapsed ? ' justify-center' : ''}`
            }
          >
            <span className="material-symbols-outlined text-xl flex-shrink-0">{item.icon}</span>
            {!collapsed && <span className="truncate">{t(`nav.${item.key}`)}</span>}
          </NavLink>
        ))}
      </nav>

      {/* Bottom */}
      <div className={`${collapsed ? 'px-2' : 'px-3'} py-3 border-t border-outline-variant/20 space-y-0.5`}>
        <NavLink
          to={ROUTES.SETTINGS}
          title={collapsed ? t('nav.settings') : undefined}
          className={({ isActive }) =>
            `sidebar-link${isActive ? ' active' : ''}${collapsed ? ' justify-center' : ''}`
          }
        >
          <span className="material-symbols-outlined text-xl">settings</span>
          {!collapsed && <span>{t('nav.settings')}</span>}
        </NavLink>
        <button
          onClick={handleLogout}
          title={collapsed ? t('nav.logout') : undefined}
          className={`sidebar-link w-full text-start rtl:text-end${collapsed ? ' justify-center' : ''}`}
        >
          <span className="material-symbols-outlined text-xl">logout</span>
          {!collapsed && <span>{t('nav.logout')}</span>}
        </button>
      </div>
    </aside>
  )
}
