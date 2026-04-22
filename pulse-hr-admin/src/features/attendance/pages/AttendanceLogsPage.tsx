import React, { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import { Avatar } from '../../../components/ui/Avatar'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { attendanceService } from '../../../services/attendance'

function GpsBadge({ isWithinGeo, mockGpsFlag }: { isWithinGeo: boolean; mockGpsFlag: boolean }) {
  const { t } = useTranslation()
  if (mockGpsFlag) return (
    <span className="badge badge-error gap-1">
      <span className="material-symbols-outlined text-sm">gps_off</span>{t('attendance.gpsStatuses.MockGps')}
    </span>
  )
  if (!isWithinGeo) return (
    <span className="badge badge-warning gap-1">
      <span className="material-symbols-outlined text-sm">location_off</span>{t('attendance.gpsStatuses.OutsideGeo')}
    </span>
  )
  return (
    <span className="badge badge-success gap-1">
      <span className="material-symbols-outlined text-sm">location_on</span>{t('attendance.gpsStatuses.WithinGeo')}
    </span>
  )
}

const TODAY = new Date().toISOString().slice(0, 10)
const MONTH_START = new Date(new Date().getFullYear(), new Date().getMonth(), 1).toISOString().slice(0, 10)

export function AttendanceLogsPage() {
  const { t } = useTranslation()
  const [dateFrom, setDateFrom] = useState(MONTH_START)
  const [dateTo, setDateTo] = useState(TODAY)
  const [mockOnly, setMockOnly] = useState(false)
  const [page, setPage] = useState(1)

  const { data, isLoading, isError } = useQuery({
    queryKey: ['attendance', dateFrom, dateTo, mockOnly, page],
    queryFn: () => attendanceService.list({
      from: dateFrom,
      to: dateTo,
      mockGpsOnly: mockOnly || undefined,
      page,
      pageSize: 50,
    }),
    placeholderData: (prev) => prev,
  })

  const items = data?.items ?? []

  const summary = {
    present: items.filter((a) => a.checkInAt).length,
    mocked: items.filter((a) => a.mockGpsFlag).length,
    outside: items.filter((a) => !a.isWithinGeo && !a.mockGpsFlag).length,
  }

  const fmtTime = (iso?: string) =>
    iso ? new Date(iso).toLocaleTimeString('en', { hour: '2-digit', minute: '2-digit', hour12: false }) : '—'

  const calcHours = (checkIn?: string, checkOut?: string) => {
    if (!checkIn || !checkOut) return null
    return ((new Date(checkOut).getTime() - new Date(checkIn).getTime()) / 3600000).toFixed(1)
  }

  return (
    <div className="space-y-6">
      <PageHeader title={t('attendance.title')} subtitle={t('attendance.subtitle')} />

      {/* Summary strip */}
      <div className="grid grid-cols-3 gap-4">
        {[
          { label: t('attendance.summary.checkedIn'), value: summary.present, icon: 'how_to_reg', color: 'text-success' },
          { label: t('attendance.summary.outsideGeofence'), value: summary.outside, icon: 'location_off', color: 'text-warning' },
          { label: t('attendance.summary.mockGpsDetected'), value: summary.mocked, icon: 'gps_off', color: 'text-error' },
        ].map((s) => (
          <div key={s.label} className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-5 flex items-center gap-4">
            <span className={`material-symbols-outlined text-2xl ${s.color}`}>{s.icon}</span>
            <div>
              <p className="text-h3 font-bold text-on-surface numeric">{s.value}</p>
              <p className="text-xs text-on-surface-variant">{s.label}</p>
            </div>
          </div>
        ))}
      </div>

      {/* Filters + Table */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30">
        <div className="p-4 flex flex-wrap gap-3 border-b border-outline-variant/20">
          <div className="flex items-center gap-2">
            <label className="text-label-md text-on-surface-variant">{t('attendance.filter.from')}</label>
            <input type="date" value={dateFrom} onChange={(e) => { setDateFrom(e.target.value); setPage(1) }} className="input-field w-auto" />
          </div>
          <div className="flex items-center gap-2">
            <label className="text-label-md text-on-surface-variant">{t('attendance.filter.to')}</label>
            <input type="date" value={dateTo} onChange={(e) => { setDateTo(e.target.value); setPage(1) }} className="input-field w-auto" />
          </div>
          <label className="flex items-center gap-2 text-label-md text-on-surface cursor-pointer">
            <input
              type="checkbox"
              checked={mockOnly}
              onChange={(e) => { setMockOnly(e.target.checked); setPage(1) }}
              className="w-4 h-4 accent-primary-container"
            />
            {t('attendance.filter.mockGpsOnly')}
          </label>
        </div>

        {isLoading ? (
          <div className="py-16 flex justify-center"><LoadingSpinner /></div>
        ) : isError ? (
          <div className="py-16 text-center text-error text-body-md">
            <span className="material-symbols-outlined text-3xl mb-2 block">error</span>
            {t('common.error')}
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-body-sm">
              <thead>
                <tr className="bg-surface-container-low border-b border-outline-variant/30">
                  {[t('attendance.columns.employee'), t('attendance.columns.date'),
                    t('attendance.columns.checkIn'), t('attendance.columns.checkOut'),
                    t('attendance.columns.hours'), t('attendance.columns.gpsStatus')].map((col) => (
                    <th key={col} className="text-start px-4 py-3 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider">
                      {col}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-outline-variant/20">
                {items.length === 0 ? (
                  <tr>
                    <td colSpan={6} className="py-12 text-center text-on-surface-variant">{t('attendance.noRecords')}</td>
                  </tr>
                ) : items.map((rec) => (
                  <tr
                    key={rec.id}
                    className={`hover:bg-surface-container/40 transition-colors ${rec.mockGpsFlag ? 'bg-error-container/10' : ''}`}
                  >
                    <td className="ps-4 py-4">
                      <div className="flex items-center gap-3">
                        <Avatar name={rec.employeeName} size="sm" />
                        <p className="font-medium text-on-surface">{rec.employeeName}</p>
                      </div>
                    </td>
                    <td className="px-4 py-4 text-on-surface">{rec.date}</td>
                    <td className="px-4 py-4 numeric text-on-surface">{fmtTime(rec.checkInAt)}</td>
                    <td className="px-4 py-4 numeric text-on-surface">{fmtTime(rec.checkOutAt)}</td>
                    <td className="px-4 py-4 numeric text-on-surface">
                      {calcHours(rec.checkInAt, rec.checkOutAt) ? `${calcHours(rec.checkInAt, rec.checkOutAt)}h` : '—'}
                    </td>
                    <td className="px-4 py-4">
                      <GpsBadge isWithinGeo={rec.isWithinGeo} mockGpsFlag={rec.mockGpsFlag} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        {/* Pagination */}
        {(data?.total ?? 0) > 50 && (
          <div className="px-6 py-4 border-t border-outline-variant/20 flex items-center justify-between text-body-sm text-on-surface-variant">
            <span>Showing {((page - 1) * 50) + 1}–{Math.min(page * 50, data?.total ?? 0)} of {data?.total}</span>
            <div className="flex gap-1">
              <button disabled={page === 1} onClick={() => setPage((p) => p - 1)} className="btn-ghost px-3 py-1 disabled:opacity-40">{t('common.prev')}</button>
              <button disabled={page * 50 >= (data?.total ?? 0)} onClick={() => setPage((p) => p + 1)} className="btn-ghost px-3 py-1 disabled:opacity-40">{t('common.next')}</button>
            </div>
          </div>
        )}
      </div>
    </div>
  )
}
