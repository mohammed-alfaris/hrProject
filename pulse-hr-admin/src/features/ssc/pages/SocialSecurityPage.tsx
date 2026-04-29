import React, { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { sscService } from '../../../services/ssc'

const MONTHS = ['','Jan','Feb','Mar','Apr','May','Jun','Jul','Aug','Sep','Oct','Nov','Dec']
const NOW = new Date()

export function SocialSecurityPage() {
  const { t } = useTranslation()
  const [year, setYear] = useState(NOW.getFullYear())
  const [month, setMonth] = useState(NOW.getMonth() + 1)

  const { data: settings } = useQuery({
    queryKey: ['ssc-settings'],
    queryFn: sscService.getSettings,
  })

  const { data: report, isLoading } = useQuery({
    queryKey: ['ssc-report', year, month],
    queryFn: () => sscService.getReport(year, month),
  })

  const activeSettings = settings?.find((s) => s.isActive) ?? settings?.[0]

  const fmt = (n: number) => n.toLocaleString('en', { minimumFractionDigits: 3, maximumFractionDigits: 3 })

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('ssc.title')}
        subtitle={t('ssc.subtitle')}
        actions={
          <button className="btn-secondary">
            <span className="material-symbols-outlined text-base">download</span>
            {t('ssc.exportReport')}
          </button>
        }
      />

      {/* Cap warning */}
      {(report?.cappedEmployeeCount ?? 0) > 0 && (
        <div className="bg-warning-container border border-warning/20 rounded-xl px-5 py-4 flex items-start gap-3">
          <span className="material-symbols-outlined text-warning mt-0.5">warning</span>
          <div>
            <p className="font-semibold text-on-surface">{t('ssc.capReachedTitle')}</p>
            <p className="text-body-sm text-on-surface-variant">
              {t('ssc.capWarning', { count: report?.cappedEmployeeCount, cap: '3,500' })}
            </p>
          </div>
        </div>
      )}

      {/* Settings summary */}
      <div className="grid sm:grid-cols-3 gap-4">
        {[
          { label: t('ssc.employeeShare'), value: activeSettings ? `${(activeSettings.employeeRate * 100).toFixed(2)}%` : '7.5%', icon: 'person', color: 'bg-primary-container/10 text-primary-container' },
          { label: t('ssc.employerShare'), value: activeSettings ? `${(activeSettings.employerRate * 100).toFixed(2)}%` : '14.25%', icon: 'business', color: 'bg-success-container text-success' },
          { label: t('ssc.monthlyCap'), value: activeSettings ? `${activeSettings.monthlyCapJod.toLocaleString()} JOD` : '3,500 JOD', icon: 'shield', color: 'bg-secondary-container text-secondary' },
        ].map((s) => (
          <div key={s.label} className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-5 flex items-center gap-4">
            <div className={`w-10 h-10 rounded-xl flex items-center justify-center ${s.color}`}>
              <span className="material-symbols-outlined">{s.icon}</span>
            </div>
            <div>
              <p className="text-h3 font-bold text-on-surface numeric">{s.value}</p>
              <p className="text-xs text-on-surface-variant">{s.label}</p>
            </div>
          </div>
        ))}
      </div>

      {/* Month selector + table */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30">
        <div className="p-4 flex items-center gap-3 border-b border-outline-variant/20">
          <select value={year} onChange={(e) => setYear(+e.target.value)} className="input-field w-auto">
            {[2024, 2025, 2026].map((y) => <option key={y}>{y}</option>)}
          </select>
          <select value={month} onChange={(e) => setMonth(+e.target.value)} className="input-field w-auto">
            {MONTHS.slice(1).map((m, i) => <option key={m} value={i + 1}>{m}</option>)}
          </select>
          {report && (
            <span className="text-on-surface-variant text-body-sm">
              {t('ssc.totalContribution')}: <strong className="numeric text-on-surface">{fmt(report.totalSsc)} JOD</strong>
            </span>
          )}
        </div>

        {isLoading ? (
          <div className="py-16 flex justify-center"><LoadingSpinner /></div>
        ) : !report ? (
          <div className="py-12 text-center text-on-surface-variant">{t('ssc.noReport')}</div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-body-sm">
              <thead>
                <tr className="bg-surface-container-low border-b border-outline-variant/30">
                  {[t('ssc.columns.employee'), t('ssc.columns.grossSalary'),
                    t('ssc.columns.sscBase'), t('ssc.columns.employeeShare'),
                    t('ssc.columns.employerShare'), t('ssc.columns.total'),
                    t('ssc.columns.capApplied')].map((col) => (
                    <th key={col} className="text-center px-4 py-3 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider">
                      {col}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-outline-variant/20">
                {report.entries.map((entry) => (
                  <tr key={entry.employeeId} className={`hover:bg-surface-container/40 transition-colors ${entry.sscCapApplied ? 'bg-warning-container/20' : ''}`}>
                    <td className="px-4 py-3.5 text-center">
                      <p className="font-medium text-on-surface">{entry.employeeName}</p>
                    </td>
                    <td className="px-4 py-3.5 numeric text-center">{fmt(entry.grossSalary)}</td>
                    <td className="px-4 py-3.5 numeric text-center">{fmt(entry.sscBase)}</td>
                    <td className="px-4 py-3.5 numeric text-error text-center">-{fmt(entry.sscEmployeeShare)}</td>
                    <td className="px-4 py-3.5 numeric text-error text-center">-{fmt(entry.sscEmployerShare)}</td>
                    <td className="px-4 py-3.5 numeric font-semibold text-on-surface text-center">{fmt(entry.totalSsc)}</td>
                    <td className="px-4 py-3.5 text-center">
                      {entry.sscCapApplied ? (
                        <span className="badge badge-warning">{t('payroll.capApplied')}</span>
                      ) : (
                        <span className="text-on-surface-variant text-xs">—</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr className="border-t-2 border-outline-variant/40 bg-surface-container-low font-semibold">
                  <td colSpan={3} className="px-4 py-3 text-on-surface text-center">{t('common.totals')}</td>
                  <td className="px-4 py-3 numeric text-error text-center">-{fmt(report.totalEmployeeShare)}</td>
                  <td className="px-4 py-3 numeric text-error text-center">-{fmt(report.totalEmployerShare)}</td>
                  <td className="px-4 py-3 numeric text-on-surface text-center">{fmt(report.totalSsc)}</td>
                  <td />
                </tr>
              </tfoot>
            </table>
          </div>
        )}
      </div>
    </div>
  )
}
