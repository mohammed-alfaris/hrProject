import { useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery } from '@tanstack/react-query'
import { Avatar } from '../../../components/ui/Avatar'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { earlyLeavesService, type EarlyLeaveRow } from '../../../services/leaves'
import { departmentService } from '../../../services/departments'

type Granularity = 'daily' | 'monthly'

function periodBounds(date: string, g: Granularity): { from: string; to: string } {
  if (g === 'daily') return { from: date, to: date }
  const d = new Date(date)
  const from = new Date(d.getFullYear(), d.getMonth(), 1).toISOString().slice(0, 10)
  const to = new Date(d.getFullYear(), d.getMonth() + 1, 0).toISOString().slice(0, 10)
  return { from, to }
}

export function EarlyLeavesTab() {
  const { t, i18n } = useTranslation()
  const isAr = i18n.language === 'ar'
  const [granularity, setGranularity] = useState<Granularity>('daily')
  const [date, setDate] = useState(() => new Date().toISOString().slice(0, 10))
  const [departmentId, setDepartmentId] = useState<string>('all')

  const { from, to } = useMemo(() => periodBounds(date, granularity), [date, granularity])

  const { data: departments } = useQuery({
    queryKey: ['departments'],
    queryFn: () => departmentService.list(),
  })

  const { data, isLoading } = useQuery({
    queryKey: ['early-leaves-list', from, to, departmentId],
    queryFn: () => earlyLeavesService.list({
      from,
      to,
      departmentId: departmentId === 'all' ? undefined : departmentId,
    }),
  })

  const rows = data ?? []
  const visible = rows.filter(r => r.status !== 'Rejected' && r.status !== 'Cancelled')

  // Monthly: aggregate per employee.
  const monthly = useMemo(() => {
    const map = new Map<string, { employeeId: string; name: string; nameEn: string; deptAr?: string | null; deptEn?: string | null; count: number; minutes: number }>()
    for (const r of visible) {
      const k = r.employeeId
      const cur = map.get(k) ?? {
        employeeId: r.employeeId,
        name: r.employeeName,
        nameEn: r.employeeNameEn,
        deptAr: r.departmentNameAr,
        deptEn: r.departmentNameEn,
        count: 0,
        minutes: 0,
      }
      cur.count += 1
      cur.minutes += r.minutes
      map.set(k, cur)
    }
    return Array.from(map.values()).sort((a, b) => b.minutes - a.minutes)
  }, [visible])

  return (
    <div className="space-y-4 p-4">
      {/* Filter bar */}
      <div className="bg-surface-container-low/40 rounded-xl p-3 flex flex-wrap gap-3 items-end">
        <div>
          <label className="block text-label-md text-on-surface-variant mb-1">{t('earlyLeavesAdmin.period')}</label>
          <div className="inline-flex rounded-full bg-white p-1 gap-1 border border-outline-variant/30">
            {(['daily', 'monthly'] as Granularity[]).map((g) => (
              <button
                key={g}
                onClick={() => setGranularity(g)}
                className={`px-5 py-1.5 rounded-full text-label-md font-medium transition-colors ${
                  granularity === g ? 'bg-primary text-white shadow-sm' : 'text-on-surface-variant hover:text-on-surface'
                }`}
              >
                {t(`earlyLeavesAdmin.granularity.${g}`)}
              </button>
            ))}
          </div>
        </div>
        {granularity === 'daily' ? (
          <div>
            <label className="block text-label-md text-on-surface-variant mb-1.5">{t('earlyLeavesAdmin.date')}</label>
            <input
              type="date"
              value={date}
              onChange={(e) => setDate(e.target.value)}
              className="bg-white border border-outline-variant/40 rounded-lg px-3 py-2 text-body-sm focus:outline-none focus:ring-2 focus:ring-primary/30"
            />
          </div>
        ) : (
          <>
            <div>
              <label className="block text-label-md text-on-surface-variant mb-1.5">{t('earlyLeavesAdmin.month')}</label>
              <select
                value={String(new Date(date).getMonth())}
                onChange={(e) => {
                  const d = new Date(date)
                  d.setMonth(Number(e.target.value))
                  setDate(d.toISOString().slice(0, 10))
                }}
                className="bg-white border border-outline-variant/40 rounded-lg px-3 py-2 text-body-sm focus:outline-none focus:ring-2 focus:ring-primary/30"
              >
                {Array.from({ length: 12 }, (_, i) => (
                  <option key={i} value={i}>
                    {new Date(2000, i, 1).toLocaleString(isAr ? 'ar' : 'en', { month: 'long' })}
                  </option>
                ))}
              </select>
            </div>
            <div>
              <label className="block text-label-md text-on-surface-variant mb-1.5">{t('earlyLeavesAdmin.year')}</label>
              <select
                value={String(new Date(date).getFullYear())}
                onChange={(e) => {
                  const d = new Date(date)
                  d.setFullYear(Number(e.target.value))
                  setDate(d.toISOString().slice(0, 10))
                }}
                className="bg-white border border-outline-variant/40 rounded-lg px-3 py-2 text-body-sm focus:outline-none focus:ring-2 focus:ring-primary/30"
              >
                {Array.from({ length: 7 }, (_, i) => {
                  const y = new Date().getFullYear() - 3 + i
                  return <option key={y} value={y}>{y}</option>
                })}
              </select>
            </div>
          </>
        )}
        <div>
          <label className="block text-label-md text-on-surface-variant mb-1.5">{t('earlyLeavesAdmin.department')}</label>
          <select
            value={departmentId}
            onChange={(e) => setDepartmentId(e.target.value)}
            className="bg-white border border-outline-variant/40 rounded-lg px-3 py-2 text-body-sm min-w-48 focus:outline-none focus:ring-2 focus:ring-primary/30"
          >
            <option value="all">{t('earlyLeavesAdmin.allDepts')}</option>
            {departments?.map(d => (
              <option key={d.id} value={d.id}>{isAr ? d.nameAr : d.nameEn}</option>
            ))}
          </select>
        </div>
      </div>

      {/* Summary chips */}
      {!isLoading && (
        <div className="flex flex-wrap gap-3 text-label-md">
          <Chip label={t('earlyLeavesAdmin.summary.totalRequests')} value={visible.length} />
          <Chip label={t('earlyLeavesAdmin.summary.totalMinutes')} value={visible.reduce((a, r) => a + r.minutes, 0)} />
          <Chip
            label={t('earlyLeavesAdmin.summary.totalHours')}
            value={(visible.reduce((a, r) => a + r.minutes, 0) / 60).toFixed(2)}
          />
        </div>
      )}

      {/* Table */}
      {isLoading ? (
        <div className="py-16 flex justify-center"><LoadingSpinner /></div>
      ) : granularity === 'daily' ? (
        <DailyTable rows={visible} isAr={isAr} t={t} />
      ) : (
        <MonthlyTable rows={monthly} isAr={isAr} t={t} />
      )}
    </div>
  )
}

function Chip({ label, value }: { label: string; value: string | number }) {
  return (
    <div className="bg-white border border-outline-variant/30 rounded-lg px-3 py-2 flex items-baseline gap-2">
      <span className="text-on-surface-variant">{label}</span>
      <span className="font-semibold text-on-surface numeric">{value}</span>
    </div>
  )
}

function DailyTable({ rows, isAr, t }: { rows: EarlyLeaveRow[]; isAr: boolean; t: (k: string) => string }) {
  if (rows.length === 0) {
    return <div className="py-12 text-center text-on-surface-variant">{t('earlyLeavesAdmin.empty')}</div>
  }
  const fmt = (s?: string) => s?.slice(0, 5) ?? '—'
  const fmtTs = (iso?: string | null) => iso
    ? new Date(iso).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false })
    : '—'
  // For boundary leaves the day closes via CheckOutAndLeaveOut — there's no
  // return scan, so ActualInAt stays null. Show leave.endTime (= WorkEnd) as
  // the implicit return. Italic styling indicates it's not a real scan.
  const renderReturn = (r: EarlyLeaveRow) => {
    if (r.actualInAt) return <span dir="ltr">{fmtTs(r.actualInAt)}</span>
    if (r.isEveningBoundary) return <span className="italic text-on-surface-variant" dir="ltr">{fmt(r.endTime)}</span>
    return <span>—</span>
  }

  return (
    <div className="bg-white rounded-xl border border-outline-variant/30 overflow-x-auto">
      <table className="w-full text-body-sm">
        <thead className="bg-surface-container-low/40 text-on-surface-variant">
          <tr>
            <th className="text-start px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.employee')}</th>
            <th className="text-start px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.department')}</th>
            <th className="text-center px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.date')}</th>
            <th className="text-center px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.planned')}</th>
            <th className="text-center px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.minutes')}</th>
            <th className="text-center px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.actualOut')}</th>
            <th className="text-center px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.actualIn')}</th>
            <th className="text-center px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.kindStatus')}</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-outline-variant/20">
          {rows.map(r => (
            <tr key={r.id} className="hover:bg-surface-container/40">
              <td className="px-4 py-3">
                <div className="flex items-center gap-3">
                  <Avatar name={isAr ? r.employeeName : r.employeeNameEn} size="sm" />
                  <span className="font-medium text-on-surface">{isAr ? r.employeeName : r.employeeNameEn}</span>
                </div>
              </td>
              <td className="px-4 py-3 text-on-surface-variant">
                {(isAr ? r.departmentNameAr : r.departmentNameEn) || '—'}
              </td>
              <td className="px-4 py-3 text-center numeric text-on-surface-variant" dir="ltr">{r.date}</td>
              <td className="px-4 py-3 text-center numeric text-on-surface" dir="ltr">{fmt(r.startTime)} → {fmt(r.endTime)}</td>
              <td className="px-4 py-3 text-center numeric font-semibold">{r.minutes}</td>
              <td className="px-4 py-3 text-center numeric text-on-surface-variant" dir="ltr">{fmtTs(r.actualOutAt)}</td>
              <td className="px-4 py-3 text-center numeric text-on-surface-variant">{renderReturn(r)}</td>
              <td className="px-4 py-3 text-center">
                <span className="text-label-sm text-on-surface-variant">
                  {t(`attendance.details.kindLabel.${r.kind}`, { defaultValue: r.kind })}
                  {' · '}
                  {t(`leave.statuses.${r.status}`, { defaultValue: r.status })}
                </span>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}

function MonthlyTable({
  rows,
  isAr,
  t,
}: {
  rows: { employeeId: string; name: string; nameEn: string; deptAr?: string | null; deptEn?: string | null; count: number; minutes: number }[]
  isAr: boolean
  t: (k: string) => string
}) {
  if (rows.length === 0) {
    return <div className="py-12 text-center text-on-surface-variant">{t('earlyLeavesAdmin.empty')}</div>
  }
  return (
    <div className="bg-white rounded-xl border border-outline-variant/30 overflow-x-auto">
      <table className="w-full text-body-sm">
        <thead className="bg-surface-container-low/40 text-on-surface-variant">
          <tr>
            <th className="text-start px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.employee')}</th>
            <th className="text-start px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.department')}</th>
            <th className="text-center px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.requestCount')}</th>
            <th className="text-center px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.totalMinutes')}</th>
            <th className="text-center px-4 py-3 font-semibold">{t('earlyLeavesAdmin.col.totalHours')}</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-outline-variant/20">
          {rows.map(r => (
            <tr key={r.employeeId} className="hover:bg-surface-container/40">
              <td className="px-4 py-3">
                <div className="flex items-center gap-3">
                  <Avatar name={isAr ? r.name : r.nameEn} size="sm" />
                  <span className="font-medium text-on-surface">{isAr ? r.name : r.nameEn}</span>
                </div>
              </td>
              <td className="px-4 py-3 text-on-surface-variant">{(isAr ? r.deptAr : r.deptEn) || '—'}</td>
              <td className="px-4 py-3 text-center numeric font-semibold">{r.count}</td>
              <td className="px-4 py-3 text-center numeric">{r.minutes}</td>
              <td className="px-4 py-3 text-center numeric font-semibold">{(r.minutes / 60).toFixed(2)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}
