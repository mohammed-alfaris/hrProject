import React, { useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useAuthStore } from '../../../store/authStore'
import { authService } from '../../../services/auth'
import { ROUTES } from '../../../config/routes'

export function LoginPage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const { setAuth } = useAuthStore()
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState('')

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    setError('')
    setLoading(true)
    try {
      const data = await authService.login(username, password)
      setAuth(
        {
          id: data.user.id,
          username: data.user.username,
          email: data.user.email,
          role: data.user.role as any,
          employeeId: data.user.employeeId ?? undefined,
          displayName: data.user.username,
        },
        data.accessToken,
        data.refreshToken,
      )
      navigate(ROUTES.DASHBOARD)
    } catch (err: any) {
      setError(err?.response?.data?.message ?? t('auth.invalidCredentials'))
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="min-h-screen bg-surface flex items-center justify-center p-4">
      <div className="w-full max-w-sm">
        {/* Logo */}
        <div className="flex flex-col items-center mb-8">
          <div className="w-14 h-14 rounded-2xl bg-primary-container flex items-center justify-center mb-4 shadow-level-2">
            <span className="text-white font-bold text-2xl">P</span>
          </div>
          <h1 className="text-h2 text-on-surface">{t('auth.loginTitle')}</h1>
          <p className="text-body-sm text-on-surface-variant mt-1">{t('auth.loginSubtitle')}</p>
        </div>

        {/* Card */}
        <div className="bg-white rounded-2xl shadow-level-2 p-8">
          <form onSubmit={handleSubmit} className="space-y-5">
            {error && (
              <div className="bg-error-container text-error text-body-sm px-4 py-3 rounded-lg flex items-center gap-2">
                <span className="material-symbols-outlined text-base">error</span>
                {error}
              </div>
            )}
            <div className="space-y-1">
              <label className="text-label-md text-on-surface">{t('auth.username')}</label>
              <div className="relative">
                <span className="absolute start-3 top-1/2 -translate-y-1/2 material-symbols-outlined text-xl text-on-surface-variant">
                  person
                </span>
                <input
                  type="text"
                  value={username}
                  onChange={(e) => setUsername(e.target.value)}
                  className="input-field ps-10"
                  placeholder="admin"
                  required
                  autoComplete="username"
                />
              </div>
            </div>
            <div className="space-y-1">
              <label className="text-label-md text-on-surface">{t('auth.password')}</label>
              <div className="relative">
                <span className="absolute start-3 top-1/2 -translate-y-1/2 material-symbols-outlined text-xl text-on-surface-variant">
                  lock
                </span>
                <input
                  type="password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  className="input-field ps-10"
                  placeholder="••••••••"
                  required
                  autoComplete="current-password"
                />
              </div>
            </div>
            <button type="submit" disabled={loading} className="btn-primary w-full justify-center py-2.5">
              {loading ? (
                <>
                  <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
                  {t('auth.signingIn')}
                </>
              ) : (
                t('auth.login')
              )}
            </button>
            <p className="text-center text-body-sm text-on-surface-variant">
              <Link to="/forgot-password" className="text-primary-container cursor-pointer hover:underline">
                {t('auth.forgotPassword')}
              </Link>
            </p>
          </form>
        </div>

        <p className="text-center text-xs text-on-surface-variant mt-6">
          {t('appName')} · {t('tagline')}
        </p>
      </div>
    </div>
  )
}
