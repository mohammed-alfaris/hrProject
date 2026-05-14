import { useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery, useMutation } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import { Avatar } from '../../../components/ui/Avatar'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { employeeService } from '../../../services/employees'
import { departmentService } from '../../../services/departments'
import { notificationsBroadcastService } from '../../../services/notifications-broadcast'

/**
 * Admin tool for sending an ad-hoc push + in-app notification to a chosen set
 * of employees (or everyone). Bilingual: Arabic + English title/body. Optional
 * image URL surfaces as the FCM banner image on Android + iOS.
 *
 * "Select all" sends to every Active employee regardless of department filter.
 */
export function SendNotificationPage() {
  const { t, i18n } = useTranslation()
  const isAr = i18n.language === 'ar'

  const [titleAr, setTitleAr] = useState('')
  const [titleEn, setTitleEn] = useState('')
  const [bodyAr, setBodyAr] = useState('')
  const [bodyEn, setBodyEn] = useState('')
  const [imageUrl, setImageUrl] = useState('')
  const [search, setSearch] = useState('')
  const [departmentId, setDepartmentId] = useState<string>('all')
  const [selectAll, setSelectAll] = useState(false)
  const [picked, setPicked] = useState<Set<string>>(new Set())
  const [result, setResult] = useState<string | null>(null)

  const { data: deps } = useQuery({
    queryKey: ['departments'],
    queryFn: () => departmentService.list(),
  })

  const { data: empResp, isLoading } = useQuery({
    queryKey: ['employees-broadcast', search, departmentId],
    queryFn: () => employeeService.list({
      q: search || undefined,
      departmentId: departmentId === 'all' ? undefined : departmentId,
      status: 'Active',
      pageSize: 500,
    }),
  })
  const employees = empResp?.items ?? []

  const toggle = (id: string) => {
    setPicked(prev => {
      const next = new Set(prev)
      if (next.has(id)) next.delete(id); else next.add(id)
      return next
    })
  }
  const togglePageAll = () => {
    setPicked(prev => {
      const next = new Set(prev)
      const allOnPageSelected = employees.every(e => next.has(e.id))
      if (allOnPageSelected) employees.forEach(e => next.delete(e.id))
      else employees.forEach(e => next.add(e.id))
      return next
    })
  }

  const sendMutation = useMutation({
    mutationFn: () => notificationsBroadcastService.send({
      titleAr: titleAr.trim(),
      titleEn: titleEn.trim(),
      bodyAr: bodyAr.trim() || undefined,
      bodyEn: bodyEn.trim() || undefined,
      imageUrl: imageUrl.trim() || undefined,
      employeeIds: selectAll ? undefined : Array.from(picked),
    }),
    onSuccess: (r) => {
      setResult(isAr
        ? `تم إرسال الإشعار إلى ${r.recipients} موظف.`
        : `Notification sent to ${r.recipients} employees.`)
      setPicked(new Set())
      setSelectAll(false)
    },
    onError: (e: any) => {
      const msg = e?.response?.data?.error || e?.message || 'Send failed'
      setResult(isAr ? `فشل الإرسال: ${msg}` : `Send failed: ${msg}`)
    },
  })

  const canSend = useMemo(() => {
    const haveTitle = titleAr.trim().length > 0 || titleEn.trim().length > 0
    const haveRecipients = selectAll || picked.size > 0
    return haveTitle && haveRecipients && !sendMutation.isPending
  }, [titleAr, titleEn, selectAll, picked, sendMutation.isPending])

  return (
    <div className="space-y-6">
      <PageHeader title={t('notificationsAdmin.title')} subtitle={t('notificationsAdmin.subtitle')} />

      <div className="grid grid-cols-1 lg:grid-cols-5 gap-6">
        {/* Compose */}
        <div className="lg:col-span-2 space-y-4 bg-white rounded-xl border border-outline-variant/30 p-5">
          <h3 className="text-title-md font-semibold text-on-surface">{t('notificationsAdmin.compose')}</h3>

          <div className="space-y-1.5">
            <label className="text-label-md text-on-surface-variant">{t('notificationsAdmin.titleAr')}</label>
            <input
              value={titleAr}
              onChange={e => setTitleAr(e.target.value)}
              dir="rtl"
              className="w-full px-3 py-2 bg-surface-container-low border border-outline-variant/40 rounded-lg focus:ring-2 focus:ring-primary/30 focus:outline-none"
              placeholder="مثال: اجتماع عام يوم الأحد"
            />
          </div>
          <div className="space-y-1.5">
            <label className="text-label-md text-on-surface-variant">{t('notificationsAdmin.titleEn')}</label>
            <input
              value={titleEn}
              onChange={e => setTitleEn(e.target.value)}
              dir="ltr"
              className="w-full px-3 py-2 bg-surface-container-low border border-outline-variant/40 rounded-lg focus:ring-2 focus:ring-primary/30 focus:outline-none"
              placeholder="e.g. All-hands on Sunday"
            />
          </div>

          <div className="space-y-1.5">
            <label className="text-label-md text-on-surface-variant">{t('notificationsAdmin.bodyAr')}</label>
            <textarea
              value={bodyAr}
              onChange={e => setBodyAr(e.target.value)}
              dir="rtl"
              rows={3}
              className="w-full px-3 py-2 bg-surface-container-low border border-outline-variant/40 rounded-lg resize-none focus:ring-2 focus:ring-primary/30 focus:outline-none"
            />
          </div>
          <div className="space-y-1.5">
            <label className="text-label-md text-on-surface-variant">{t('notificationsAdmin.bodyEn')}</label>
            <textarea
              value={bodyEn}
              onChange={e => setBodyEn(e.target.value)}
              dir="ltr"
              rows={3}
              className="w-full px-3 py-2 bg-surface-container-low border border-outline-variant/40 rounded-lg resize-none focus:ring-2 focus:ring-primary/30 focus:outline-none"
            />
          </div>

          <div className="space-y-1.5">
            <label className="text-label-md text-on-surface-variant">{t('notificationsAdmin.imageUrl')}</label>
            <input
              value={imageUrl}
              onChange={e => setImageUrl(e.target.value)}
              dir="ltr"
              placeholder="https://…"
              className="w-full px-3 py-2 bg-surface-container-low border border-outline-variant/40 rounded-lg focus:ring-2 focus:ring-primary/30 focus:outline-none"
            />
            {imageUrl.trim() && (
              <div className="mt-2 rounded-lg overflow-hidden border border-outline-variant/30 bg-surface-container-low">
                <img src={imageUrl} alt="" className="w-full max-h-48 object-cover" onError={(e) => (e.currentTarget.style.display = 'none')} />
              </div>
            )}
          </div>

          <div className="pt-2 border-t border-outline-variant/30">
            <label className="flex items-center gap-2 cursor-pointer">
              <input
                type="checkbox"
                checked={selectAll}
                onChange={e => setSelectAll(e.target.checked)}
                className="w-4 h-4 accent-primary"
              />
              <span className="text-on-surface font-medium">{t('notificationsAdmin.toAllActive')}</span>
            </label>
            {!selectAll && (
              <p className="text-label-sm text-on-surface-variant mt-1">
                {t('notificationsAdmin.pickedCount', { count: picked.size })}
              </p>
            )}
          </div>

          <button
            onClick={() => sendMutation.mutate()}
            disabled={!canSend}
            className="w-full mt-2 py-3 rounded-lg bg-primary text-white font-semibold disabled:bg-on-surface-variant/30 disabled:cursor-not-allowed hover:bg-primary/90 transition-colors"
          >
            {sendMutation.isPending ? t('common.sending') : t('notificationsAdmin.send')}
          </button>

          {result && (
            <p className="text-body-sm text-center pt-1" style={{ color: result.includes('فشل') || result.includes('failed') ? '#b3261e' : '#1b5e20' }}>
              {result}
            </p>
          )}
        </div>

        {/* Employee picker */}
        <div className="lg:col-span-3 bg-white rounded-xl border border-outline-variant/30 overflow-hidden">
          <div className="p-4 border-b border-outline-variant/30 flex flex-wrap gap-3 items-center">
            <input
              value={search}
              onChange={e => setSearch(e.target.value)}
              placeholder={t('common.search')}
              className="flex-1 min-w-48 px-3 py-2 bg-surface-container-low border border-outline-variant/40 rounded-lg focus:ring-2 focus:ring-primary/30 focus:outline-none"
            />
            <select
              value={departmentId}
              onChange={e => setDepartmentId(e.target.value)}
              className="px-3 py-2 bg-surface-container-low border border-outline-variant/40 rounded-lg focus:ring-2 focus:ring-primary/30 focus:outline-none"
            >
              <option value="all">{t('notificationsAdmin.allDepts')}</option>
              {deps?.map(d => <option key={d.id} value={d.id}>{isAr ? d.nameAr : d.nameEn}</option>)}
            </select>
            <button
              onClick={togglePageAll}
              disabled={selectAll || employees.length === 0}
              className="px-3 py-2 rounded-lg border border-outline-variant/40 text-on-surface-variant hover:bg-surface-container disabled:opacity-40 disabled:cursor-not-allowed"
            >
              {t('notificationsAdmin.togglePage')}
            </button>
          </div>

          {isLoading ? (
            <div className="py-16 flex justify-center"><LoadingSpinner /></div>
          ) : employees.length === 0 ? (
            <div className="py-12 text-center text-on-surface-variant">{t('notificationsAdmin.noEmployees')}</div>
          ) : (
            <div className="overflow-x-auto max-h-[60vh] overflow-y-auto">
              <table className="w-full text-body-sm">
                <thead className="bg-surface-container-low/40 text-on-surface-variant sticky top-0">
                  <tr>
                    <th className="px-3 py-2 w-10"></th>
                    <th className="text-start px-3 py-2 font-semibold">{t('notificationsAdmin.col.employee')}</th>
                    <th className="text-start px-3 py-2 font-semibold">{t('notificationsAdmin.col.code')}</th>
                    <th className="text-start px-3 py-2 font-semibold">{t('notificationsAdmin.col.department')}</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-outline-variant/20">
                  {employees.map(e => {
                    const checked = selectAll || picked.has(e.id)
                    return (
                      <tr
                        key={e.id}
                        onClick={() => !selectAll && toggle(e.id)}
                        className={`hover:bg-surface-container/40 cursor-pointer ${selectAll ? 'opacity-60' : ''}`}
                      >
                        <td className="px-3 py-2">
                          <input
                            type="checkbox"
                            checked={checked}
                            disabled={selectAll}
                            onChange={() => toggle(e.id)}
                            onClick={(ev) => ev.stopPropagation()}
                            className="w-4 h-4 accent-primary"
                          />
                        </td>
                        <td className="px-3 py-2">
                          <div className="flex items-center gap-2">
                            <Avatar name={e.displayName} size="sm" />
                            <span className="font-medium text-on-surface">{e.displayName}</span>
                          </div>
                        </td>
                        <td className="px-3 py-2 text-on-surface-variant numeric">{e.employeeCode}</td>
                        <td className="px-3 py-2 text-on-surface-variant">{e.department?.name ?? '—'}</td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>
      </div>
    </div>
  )
}
