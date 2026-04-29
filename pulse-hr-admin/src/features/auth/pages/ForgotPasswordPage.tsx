import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { authService } from '../../../services/auth'

export function ForgotPasswordPage() {
  const { t } = useTranslation()
  const [username, setUsername] = useState('')
  const [loading, setLoading] = useState(false)
  const [sent, setSent] = useState(false)
  const [devToken, setDevToken] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    setError(null)
    setLoading(true)
    try {
      const r = await authService.forgotPassword(username)
      setSent(true)
      setDevToken(r?.devToken ?? null)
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
          <h1 className="text-h2 text-on-surface">{t('auth.forgotTitle')}</h1>
          <p className="text-body-sm text-on-surface-variant mt-1">{t('auth.forgotSubtitle')}</p>
        </div>

        <div className="bg-white rounded-2xl shadow-level-2 p-6">
          {sent ? (
            <div className="space-y-4">
              <div className="bg-success-container/30 text-success p-3 rounded-lg text-body-sm">
                {t('auth.forgotSent')}
              </div>
              {devToken && (
                <div className="bg-warning/10 text-warning p-3 rounded-lg text-label-sm break-all">
                  <strong>DEV:</strong> {devToken}
                  <p className="mt-2">
                    <Link to={`/reset-password?token=${encodeURIComponent(devToken)}`} className="underline">
                      {t('auth.resetNowLink')}
                    </Link>
                  </p>
                </div>
              )}
              <Link to="/login" className="block text-center text-body-sm text-primary hover:underline">
                {t('auth.backToLogin')}
              </Link>
            </div>
          ) : (
            <form onSubmit={handleSubmit} className="space-y-4">
              <label className="block">
                <span className="block text-label-md text-on-surface-variant mb-1.5">{t('auth.username')}</span>
                <div className="relative">
                  <span className="material-symbols-outlined absolute top-1/2 -translate-y-1/2 start-3 text-on-surface-variant">person</span>
                  <input
                    type="text"
                    value={username}
                    onChange={(e) => setUsername(e.target.value)}
                    autoFocus
                    required
                    className="w-full bg-surface-container-low border border-outline-variant/40 rounded-lg ps-10 pe-3 py-2.5"
                  />
                </div>
              </label>
              {error && (
                <div className="bg-error-container text-error text-body-sm px-4 py-3 rounded-lg flex items-center gap-2">
                  <span className="material-symbols-outlined text-base">error</span>
                  {error}
                </div>
              )}
              <button
                type="submit"
                disabled={loading}
                className="btn-primary w-full py-2.5 rounded-lg"
              >
                {loading ? t('common.sending') : t('auth.sendResetLink')}
              </button>
              <Link to="/login" className="block text-center text-body-sm text-primary hover:underline">
                {t('auth.backToLogin')}
              </Link>
            </form>
          )}
        </div>
      </div>
    </div>
  )
}
