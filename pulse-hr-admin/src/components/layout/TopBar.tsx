import React, { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useNavigate } from 'react-router-dom'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useUiStore } from '../../store/uiStore'
import { useAuthStore } from '../../store/authStore'
import { Avatar } from '../ui/Avatar'
import { notificationsService } from '../../services/notifications'

export function TopBar() {
  const { t, i18n } = useTranslation()
  const isAr = i18n.language?.startsWith('ar')
  const { language, setLanguage } = useUiStore()
  const { user } = useAuthStore()
  const qc = useQueryClient()
  const navigate = useNavigate()
  const [bellOpen, setBellOpen] = useState(false)

  const toggleLang = () => setLanguage(language === 'en' ? 'ar' : 'en')

  const { data: countData } = useQuery({
    queryKey: ['notifications', 'unread-count'],
    queryFn: () => notificationsService.unreadCount(),
    refetchInterval: 30_000,
  })
  const unread = countData?.count ?? 0

  const { data: items, refetch } = useQuery({
    queryKey: ['notifications', 'list'],
    queryFn: () => notificationsService.list(false),
    enabled: bellOpen,
  })

  const handleClick = async (id: string, url?: string | null) => {
    await notificationsService.markRead(id)
    qc.invalidateQueries({ queryKey: ['notifications'] })
    setBellOpen(false)
    if (url) navigate(url)
  }

  const handleMarkAll = async () => {
    await notificationsService.markAllRead()
    qc.invalidateQueries({ queryKey: ['notifications'] })
    refetch()
  }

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
          title={t('common.toggleLanguage')}
        >
          {language === 'en' ? 'العربية' : 'English'}
        </button>

        {/* Notifications */}
        <div className="relative">
          <button
            onClick={() => setBellOpen((v) => !v)}
            className="btn-ghost p-2 relative"
            title={t('notifications.title')}
          >
            <span className="material-symbols-outlined text-xl">notifications</span>
            {unread > 0 && (
              <span className="absolute top-1 end-1 min-w-[18px] h-[18px] px-1 bg-error text-white text-[10px] rounded-full flex items-center justify-center font-semibold">
                {unread > 99 ? '99+' : unread}
              </span>
            )}
          </button>
          {bellOpen && (
            <div className="absolute end-0 mt-2 w-80 bg-white rounded-xl shadow-level-3 border border-outline-variant/30 z-50 max-h-96 overflow-y-auto">
              <div className="px-4 py-3 border-b border-outline-variant/20 flex items-center justify-between">
                <p className="font-semibold text-on-surface text-sm">{t('notifications.title')}</p>
                {unread > 0 && (
                  <button onClick={handleMarkAll} className="text-xs text-primary-container hover:underline">
                    {t('notifications.markAllRead')}
                  </button>
                )}
              </div>
              {!items?.length ? (
                <p className="px-4 py-8 text-center text-on-surface-variant text-sm">{t('notifications.empty')}</p>
              ) : (
                <ul className="divide-y divide-outline-variant/20">
                  {items.map((n) => (
                    <li
                      key={n.id}
                      onClick={() => handleClick(n.id, n.url)}
                      className={`px-4 py-3 cursor-pointer hover:bg-surface-container/40 ${!n.isRead ? 'bg-primary-container/5' : ''}`}
                    >
                      <div className="flex items-start gap-2">
                        {!n.isRead && <span className="w-2 h-2 mt-1.5 rounded-full bg-primary-container flex-shrink-0" />}
                        <div className="flex-1 min-w-0">
                          <p className="text-sm font-medium text-on-surface">{isAr ? n.titleAr : n.titleEn}</p>
                          {(n.bodyAr || n.bodyEn) && (
                            <p className="text-xs text-on-surface-variant mt-0.5 line-clamp-2">{isAr ? n.bodyAr : n.bodyEn}</p>
                          )}
                          <p className="text-[11px] text-on-surface-variant mt-1 numeric" dir="ltr">
                            {new Date(n.createdAt).toLocaleString(i18n.language)}
                          </p>
                        </div>
                      </div>
                    </li>
                  ))}
                </ul>
              )}
            </div>
          )}
        </div>

        {/* Help */}
        <button className="btn-ghost p-2" title={t('common.help') || 'Help'}>
          <span className="material-symbols-outlined text-xl">help_outline</span>
        </button>

        {/* Process Payroll CTA */}
        <button onClick={() => navigate('/payroll')} className="btn-primary ms-2 hidden sm:flex">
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
