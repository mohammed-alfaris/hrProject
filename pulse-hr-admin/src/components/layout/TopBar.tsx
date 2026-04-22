import React from 'react'
import { useTranslation } from 'react-i18next'
import { useUiStore } from '../../store/uiStore'
import { useAuthStore } from '../../store/authStore'
import { Avatar } from '../ui/Avatar'

export function TopBar() {
  const { t } = useTranslation()
  const { language, setLanguage } = useUiStore()
  const { user } = useAuthStore()

  const toggleLang = () => setLanguage(language === 'en' ? 'ar' : 'en')

  return (
    <header className="h-14 bg-white/90 backdrop-blur-sm border-b border-outline-variant/30 flex items-center justify-between px-6 flex-shrink-0 sticky top-0 z-20">
      {/* Left: brand */}
      <div className="flex items-center gap-2">
        <span className="font-bold text-primary-container text-sm tracking-wide">
          {t('appName')}
        </span>
        <span className="text-outline text-xs hidden sm:inline">—</span>
        <span className="text-on-surface-variant text-xs hidden sm:inline">
          {t('tagline')}
        </span>
      </div>

      {/* Right: actions */}
      <div className="flex items-center gap-1">
        {/* Language toggle */}
        <button
          onClick={toggleLang}
          className="btn-ghost text-xs font-semibold px-2.5 py-1.5 rounded-full"
          title="Toggle language"
        >
          {language === 'en' ? 'العربية' : 'English'}
        </button>

        {/* Notifications */}
        <button className="btn-ghost p-2 relative">
          <span className="material-symbols-outlined text-xl">notifications</span>
          <span className="absolute top-1.5 end-1.5 w-2 h-2 bg-error rounded-full" />
        </button>

        {/* Help */}
        <button className="btn-ghost p-2">
          <span className="material-symbols-outlined text-xl">help_outline</span>
        </button>

        {/* Process Payroll CTA */}
        <button className="btn-primary ms-2 hidden sm:flex">
          <span className="material-symbols-outlined text-base">payments</span>
          {t('payroll.title')}
        </button>

        {/* Avatar */}
        {user && (
          <div className="ms-2">
            <Avatar name={user.displayName} size="sm" />
          </div>
        )}
      </div>
    </header>
  )
}
