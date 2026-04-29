import { useNavigate } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useAuthStore } from '../../../store/authStore'

/**
 * Landing page for users whose role doesn't grant admin-web access (Employee, Manager).
 * They sign in successfully but the admin pages aren't for them — point them to the mobile app.
 */
export function NoAdminAccessPage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const { user, logout } = useAuthStore()

  const handleLogout = () => {
    logout()
    navigate('/login')
  }

  return (
    <div className="min-h-screen bg-surface flex items-center justify-center p-4">
      <div className="w-full max-w-md text-center">
        <div className="w-16 h-16 mx-auto rounded-2xl bg-primary-container flex items-center justify-center mb-6 shadow-level-2">
          <span className="material-symbols-outlined text-white text-4xl">phone_iphone</span>
        </div>
        <h1 className="text-h2 text-on-surface mb-2">{t('noAdmin.title')}</h1>
        <p className="text-body-md text-on-surface-variant mb-6">
          {t('noAdmin.subtitle', { name: user?.displayName ?? user?.username ?? '' })}
        </p>
        <div className="bg-white rounded-2xl shadow-level-1 border border-outline-variant/30 p-6 text-start">
          <p className="text-body-sm text-on-surface mb-3">{t('noAdmin.what')}</p>
          <ul className="text-body-sm text-on-surface-variant space-y-2 ms-5 list-disc">
            <li>{t('noAdmin.bullet1')}</li>
            <li>{t('noAdmin.bullet2')}</li>
            <li>{t('noAdmin.bullet3')}</li>
            <li>{t('noAdmin.bullet4')}</li>
          </ul>
        </div>
        <button onClick={handleLogout} className="mt-6 px-5 py-2.5 rounded-lg bg-error-container text-error font-medium">
          {t('nav.logout')}
        </button>
      </div>
    </div>
  )
}
