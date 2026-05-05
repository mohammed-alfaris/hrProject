import { useEffect, useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery } from '@tanstack/react-query'
import { QRCodeSVG } from 'qrcode.react'
import { qrService } from '../../../services/qr'

/**
 * Full-screen kiosk page. Displays a rotating QR for the chosen branch.
 *
 * Public — no login required so the entrance display can stay on indefinitely
 * without an HR session. Both endpoints it calls (/attendance/qr/branches +
 * /attendance/qr/issue) are AllowAnonymous; the scan endpoint that mobile hits
 * still requires authentication + geofence, so the worst a stranger can do via
 * this page is mint short-lived tokens that expire in 60s.
 */
export function KioskPage() {
  const { t, i18n } = useTranslation()
  const isAr = i18n.language === 'ar'
  const [branchId, setBranchId] = useState<string | null>(null)

  const { data: branches } = useQuery({
    queryKey: ['kiosk-branches'],
    queryFn: qrService.branches,
  })

  // Auto-select first branch when list loads
  useEffect(() => {
    if (!branchId && branches && branches.length > 0) setBranchId(branches[0].id)
  }, [branches, branchId])

  // Poll the issue endpoint every 5s. React Query's refetchInterval handles this cleanly.
  const qrQuery = useQuery({
    queryKey: ['qr-issue', branchId],
    queryFn: () => qrService.issue(branchId!),
    enabled: !!branchId,
    refetchInterval: 5000,
    refetchOnWindowFocus: false,
  })

  // Live countdown — visual cue for "this code expires in N seconds"
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const id = setInterval(() => setNow(Date.now()), 500)
    return () => clearInterval(id)
  }, [])
  const secondsLeft = useMemo(() => {
    if (!qrQuery.data) return 0
    const exp = new Date(qrQuery.data.expiresAt).getTime()
    return Math.max(0, Math.round((exp - now) / 1000))
  }, [qrQuery.data, now])

  const branchOptions = branches ?? []
  const selectedBranch = branchOptions.find(b => b.id === branchId)

  return (
    <div
      style={{
        position: 'fixed',
        inset: 0,
        background: '#0b1530',
        color: 'white',
        display: 'flex',
        flexDirection: 'column',
        alignItems: 'center',
        justifyContent: 'center',
        gap: 32,
        padding: 32,
        zIndex: 1000,
      }}
    >
      {/* Branch selector — small, top-right corner */}
      <div style={{ position: 'absolute', top: 24, [isAr ? 'left' : 'right']: 24 }}>
        <select
          value={branchId ?? ''}
          onChange={(e) => setBranchId(e.target.value)}
          style={{
            background: 'rgba(255,255,255,0.1)',
            color: 'white',
            border: '1px solid rgba(255,255,255,0.2)',
            borderRadius: 8,
            padding: '8px 12px',
            fontSize: 14,
            cursor: 'pointer',
          }}
        >
          {branchOptions.map(b => (
            <option key={b.id} value={b.id} style={{ color: 'black' }}>
              {isAr ? b.nameAr : b.nameEn}
            </option>
          ))}
        </select>
      </div>

      {/* Title */}
      <div style={{ textAlign: 'center' }}>
        <h1 style={{ fontSize: 36, fontWeight: 800, margin: 0 }}>
          {t('kiosk.title', { defaultValue: isAr ? 'تسجيل الحضور بمسح رمز QR' : 'Scan to Check In/Out' })}
        </h1>
        {selectedBranch && (
          <p style={{ fontSize: 18, opacity: 0.7, margin: '8px 0 0' }}>
            {isAr ? selectedBranch.nameAr : selectedBranch.nameEn}
          </p>
        )}
      </div>

      {/* QR */}
      <div
        style={{
          background: 'white',
          padding: 24,
          borderRadius: 16,
          boxShadow: '0 16px 48px rgba(0,0,0,0.4)',
        }}
      >
        {qrQuery.data?.qrPayload ? (
          <QRCodeSVG value={qrQuery.data.qrPayload} size={360} level="M" />
        ) : (
          <div style={{ width: 360, height: 360, display: 'flex', alignItems: 'center', justifyContent: 'center', color: '#888' }}>
            {qrQuery.isLoading ? '…' : (qrQuery.isError ? '⚠' : '')}
          </div>
        )}
      </div>

      {/* Countdown + clock */}
      <div style={{ textAlign: 'center' }}>
        <div style={{ fontSize: 52, fontWeight: 700, fontFamily: 'monospace' }}>
          {new Date(now).toLocaleTimeString(isAr ? 'ar' : 'en', { hour: '2-digit', minute: '2-digit', second: '2-digit' })}
        </div>
        <div style={{ fontSize: 16, opacity: 0.6, marginTop: 4 }}>
          {isAr
            ? `يتم تحديث الرمز خلال ${secondsLeft} ثانية`
            : `New code in ${secondsLeft}s`}
        </div>
      </div>

      {qrQuery.isError && (
        <div style={{ position: 'absolute', bottom: 24, color: '#ff8080', fontSize: 14 }}>
          {isAr ? 'فقدنا الاتصال — جاري إعادة المحاولة…' : 'Lost connection — retrying…'}
        </div>
      )}
    </div>
  )
}
