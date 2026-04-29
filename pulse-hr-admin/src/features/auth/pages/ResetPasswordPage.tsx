import { useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { authService } from '../../../services/auth'

export function ResetPasswordPage() {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  const [token, setToken] = useState(params.get('token') ?? '')
  const [newPassword, setNewPassword] = useState('')
  const [confirm, setConfirm] = useState('')
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    setError(null)
    if (newPassword !== confirm) {
      setError(t('auth.passwordsDontMatch'))
      return
    }
    setLoading(true)
    try {
      await authService.resetPassword(token, newPassword)
      navigate('/login?reset=1')
    } catch (err: any) {
      setError(err?.response?.data?.error ?? t('common.error'))
    } finally {
      setLoading(false)
    }
  }

  return (
    <div className="min-h-screen bg-surface flex items-center justify-center p-4">
      <div className="w-full max-w-sm">
        <div className="flex flex-col items-center mb-8">
          <div className="w-14 h-14 rounded-2xl bg-primary-container flex items-center justify-center mb-4 shadow-level-2">
            <span className="text-white font-bold text-2xl">P</span>
          </div>
          <h1 className="text-h2 text-on-surface">{t('auth.resetTitle')}</h1>
          <p className="text-body-sm text-on-surface-variant mt-1">{t('auth.resetSubtitle')}</p>
        </div>

        <div className="bg-white rounded-2xl shadow-level-2 p-6">
          <form onSubmit={handleSubmit} className="space-y-4">
            <label className="block">
              <span className="block text-label-md text-on-surface-variant mb-1.5">{t('auth.resetToken')}</span>
              <input
                type="text"
                value={token}
                onChange={(e) => setToken(e.target.value)}
                required
                className="w-full bg-surface-container-low border border-outline-variant/40 rounded-lg px-3 py-2.5 numeric break-all"
                dir="ltr"
              />
            </label>
            <label className="block">
              <span className="block text-label-md text-on-surface-variant mb-1.5">{t('auth.newPassword')}</span>
              <input
                type="password"
                value={newPassword}
                onChange={(e) => setNewPassword(e.target.value)}
                required
                className="w-full bg-surface-container-low border border-outline-variant/40 rounded-lg px-3 py-2.5"
              />
              <p className="text-label-sm text-on-surface-variant mt-1">{t('users.passwordPolicy')}</p>
            </label>
            <label className="block">
              <span className="block text-label-md text-on-surface-variant mb-1.5">{t('auth.confirmPassword')}</span>
              <input
                type="password"
                value={confirm}
                onChange={(e) => setConfirm(e.target.value)}
                required
                className="w-full bg-surface-container-low border border-outline-variant/40 rounded-lg px-3 py-2.5"
              />
            </label>
            {error && (
              <div className="bg-error-container text-error text-body-sm px-4 py-3 rounded-lg flex items-center gap-2">
                <span className="material-symbols-outlined text-base">error</span>
                {error}
              </div>
            )}
            <button type="submit" disabled={loading} className="btn-primary w-full py-2.5 rounded-lg">
              {loading ? t('common.saving') : t('auth.resetPassword')}
            </button>
            <Link to="/login" className="block text-center text-body-sm text-primary hover:underline">
              {t('auth.backToLogin')}
            </Link>
          </form>
        </div>
      </div>
    </div>
  )
}
