import React, { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import { KpiCard } from '../../../components/ui/KpiCard'
import { Modal } from '../../../components/ui/Modal'
import { Avatar } from '../../../components/ui/Avatar'
import { PayrollStatusBadge } from '../../../components/ui/Badge'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { payrollService } from '../../../services/payroll'

const MONTHS = ['','Jan','Feb','Mar','Apr','May','Jun','Jul','Aug','Sep','Oct','Nov','Dec']
const NOW = new Date()

export function PayrollProcessingPage() {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const [runModalOpen, setRunModalOpen] = useState(false)
  const [search, setSearch] = useState('')
  const [selectedRunId, setSelectedRunId] = useState<string | null>(null)
  const [newMonth, setNewMonth] = useState(NOW.getMonth() + 1)
  const [newYear, setNewYear] = useState(NOW.getFullYear())

  const { data: runs = [], isLoading: runsLoading } = useQuery({
    queryKey: ['payroll-runs'],
    queryFn: () => payrollService.listRuns(),
  })

  const latestRun = selectedRunId
    ? runs.find((r) => r.id === selectedRunId) ?? runs[0]
    : runs[0]

  const { data: entries = [], isLoading: entriesLoading } = useQuery({
    queryKey: ['payroll-entries', latestRun?.id],
    queryFn: () => payrollService.getEntries(latestRun!.id),
    enabled: !!latestRun?.id,
  })

  const createMutation = useMutation({
    mutationFn: () => payrollService.createRun(newMonth, newYear),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['payroll-runs'] }); setRunModalOpen(false) },
  })

  const approveMutation = useMutation({
    mutationFn: (id: string) => payrollService.approveRun(id),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['payroll-runs'] }),
  })

  const deleteMutation = useMutation({
    mutationFn: (id: string) => payrollService.deleteRun(id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['payroll-runs'] })
      setSelectedRunId(null)
    },
  })

  const filtered = entries.filter((e) =>
    !search || e.employeeName.toLowerCase().includes(search.toLowerCase())
  )

  const fmt = (n: number) => n.toLocaleString('en', { minimumFractionDigits: 3, maximumFractionDigits: 3 })

  if (runsLoading) return <div className="flex justify-center py-24"><LoadingSpinner /></div>

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('payroll.title')}
        subtitle={latestRun
          ? t('payroll.subtitle', { month: MONTHS[latestRun.month], year: latestRun.year })
          : t('payroll.noRuns')}
        actions={
          <div className="flex gap-2">
            {latestRun && (latestRun.status === 'Draft' || latestRun.status === 'UnderReview') && (
              <>
                <button
                  className="btn-secondary"
                  onClick={() => approveMutation.mutate(latestRun.id)}
                  disabled={approveMutation.isPending}
                >
                  <span className="material-symbols-outlined text-base">check_circle</span>
                  {t('payroll.approve')}
                </button>
                <button
                  className="btn-ghost text-error border border-error/40 hover:bg-error/10 px-3"
                  onClick={() => {
                    if (confirm(t('payroll.deleteConfirm'))) deleteMutation.mutate(latestRun.id)
                  }}
                  disabled={deleteMutation.isPending}
                  title={t('payroll.deleteRun')}
                >
                  <span className="material-symbols-outlined text-base">delete</span>
                  {t('payroll.deleteRun')}
                </button>
              </>
            )}
            <button className="btn-primary" onClick={() => setRunModalOpen(true)}>
              <span className="material-symbols-outlined text-base">play_arrow</span>
              {t('payroll.runPayroll')}
            </button>
          </div>
        }
      />

      {/* Run selector */}
      {runs.length > 1 && (
        <div className="flex gap-2 overflow-x-auto pb-1">
          {runs.map((r) => (
            <button
              key={r.id}
              onClick={() => setSelectedRunId(r.id)}
              className={`px-3 py-1.5 rounded-lg text-label-md whitespace-nowrap transition-colors ${
                (latestRun?.id === r.id)
                  ? 'bg-primary-container text-white'
                  : 'text-on-surface-variant border border-outline-variant/40 hover:bg-surface-container'
              }`}
            >
              {MONTHS[r.month]} {r.year}
              <PayrollStatusBadge status={r.status} />
            </button>
          ))}
        </div>
      )}

      {/* Summary cards */}
      {latestRun && (
        <div className="grid grid-cols-2 lg:grid-cols-4 gap-4">
          <KpiCard icon="account_balance_wallet" title={t('payroll.totalGross')}
            value={`${(latestRun.totalGross / 1000).toFixed(1)}K`} subtitle="JOD" />
          <KpiCard icon="shield" iconBg="bg-warning/10" iconColor="text-warning"
            title={t('payroll.totalSsc')}
            value={`${(latestRun.totalSscEmployee / 1000).toFixed(1)}K`}
            subtitle={`${latestRun.entryCount} employees`} subtitleVariant="warning" />
          <KpiCard icon="receipt" iconBg="bg-error/10" iconColor="text-error"
            title={t('payroll.totalTax')} value={`${(latestRun.totalTax / 1000).toFixed(1)}K`}
            subtitle="Income Tax withheld" />
          <KpiCard icon="payments" title={t('payroll.totalNet')}
            value={`${(latestRun.totalNet / 1000).toFixed(1)}K`}
            subtitle="JOD · Ready to transfer" highlight />
        </div>
      )}

      {/* Table */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30">
        <div className="p-4 flex items-center justify-between gap-3 border-b border-outline-variant/20">
          <div className="relative flex-1 max-w-xs">
            <span className="absolute start-3 top-1/2 -translate-y-1/2 material-symbols-outlined text-xl text-on-surface-variant">search</span>
            <input
              type="text" value={search} onChange={(e) => setSearch(e.target.value)}
              className="input-field ps-10" placeholder={t('payroll.search')}
            />
          </div>
        </div>

        <div className="overflow-x-auto">
          {entriesLoading ? (
            <div className="py-16 flex justify-center"><LoadingSpinner /></div>
          ) : (
            <table className="w-full text-body-sm">
              <thead>
                <tr className="bg-surface-container-low border-b border-outline-variant/30">
                  {[
                    { label: t('payroll.columns.employee'), align: 'start' },
                    { label: t('payroll.columns.basic'), align: 'end' },
                    { label: t('payroll.columns.allowances'), align: 'end' },
                    { label: t('employees.adjustments.bonus'), align: 'end' },
                    { label: t('payroll.columns.grossToSsc'), align: 'end' },
                    { label: t('payroll.columns.ssc'), align: 'end' },
                    { label: t('payroll.columns.incomeTax'), align: 'end' },
                    { label: t('employees.adjustments.deduction'), align: 'end' },
                    { label: t('payroll.columns.netSalary'), align: 'end' },
                    { label: t('payroll.columns.status'), align: 'start' },
                  ].map(({ label, align }) => (
                    <th key={label}
                      className={`py-3 px-4 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider text-${align}`}
                    >{label}</th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-outline-variant/20">
                {filtered.length === 0 ? (
                  <tr><td colSpan={10} className="py-12 text-center text-on-surface-variant">
                    {latestRun ? t('payroll.noEntries') : t('payroll.noEntriesHint')}
                  </td></tr>
                ) : filtered.map((entry) => (
                  <tr key={entry.id}
                    className={`hover:bg-surface-container/40 transition-colors ${entry.sscCapApplied ? 'bg-warning-container/20' : ''}`}
                  >
                    <td className="ps-4 pe-2 py-4">
                      <div className="flex items-center gap-3">
                        <Avatar name={entry.employeeName} size="sm" />
                        <p className="font-medium text-on-surface">{entry.employeeName}</p>
                      </div>
                    </td>
                    <td className="px-4 py-4 text-end numeric">{fmt(entry.basicSalary)}</td>
                    <td className="px-4 py-4 text-end numeric">{fmt(entry.totalAllowances)}</td>
                    <td className="px-4 py-4 text-end numeric text-success">
                      {(entry.totalBonuses ?? 0) > 0 ? `+${fmt(entry.totalBonuses)}` : '—'}
                    </td>
                    <td className="px-4 py-4 text-end">
                      <span className="numeric">{fmt(entry.sscBase)}</span>
                      {entry.sscCapApplied && <p className="text-xs text-warning">▲ {t('payroll.capApplied')}</p>}
                    </td>
                    <td className="px-4 py-4 text-end numeric text-error">-{fmt(entry.sscEmployeeShare)}</td>
                    <td className="px-4 py-4 text-end numeric text-error">
                      {entry.incomeTaxMonthly > 0 ? `-${fmt(entry.incomeTaxMonthly)}` : '0.000'}
                    </td>
                    <td className="px-4 py-4 text-end numeric text-error">
                      {(entry.otherDeductions ?? 0) > 0 ? `-${fmt(entry.otherDeductions)}` : '—'}
                    </td>
                    <td className="px-4 py-4 text-end numeric font-semibold text-on-surface">{fmt(entry.netSalary)}</td>
                    <td className="px-4 py-4">
                      <PayrollStatusBadge status={entry.status} />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      </div>

      {/* Run Payroll Modal */}
      <Modal
        open={runModalOpen}
        onClose={() => setRunModalOpen(false)}
        title={t('payroll.runModal.title')}
        footer={
          <>
            <button className="btn-secondary" onClick={() => setRunModalOpen(false)}>
              {t('payroll.runModal.cancel')}
            </button>
            <button
              className="btn-primary"
              onClick={() => createMutation.mutate()}
              disabled={createMutation.isPending}
            >
              {createMutation.isPending ? (
                <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
              ) : (
                <span className="material-symbols-outlined text-base">play_arrow</span>
              )}
              {t('payroll.runModal.proceed')}
            </button>
          </>
        }
      >
        <div className="space-y-4">
          <div className="flex items-start gap-3 p-4 bg-warning-container rounded-xl">
            <span className="material-symbols-outlined text-warning mt-0.5">warning</span>
            <p className="text-body-sm text-on-surface">
              {t('payroll.runModal.confirm', { month: MONTHS[newMonth], year: newYear, count: '—' })}
            </p>
          </div>
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="text-label-md text-on-surface block mb-1">{t('common.month')}</label>
              <select value={newMonth} onChange={(e) => setNewMonth(+e.target.value)} className="input-field">
                {MONTHS.slice(1).map((m, i) => <option key={m} value={i + 1}>{m}</option>)}
              </select>
            </div>
            <div>
              <label className="text-label-md text-on-surface block mb-1">{t('common.year')}</label>
              <select value={newYear} onChange={(e) => setNewYear(+e.target.value)} className="input-field">
                {[2024, 2025, 2026].map((y) => <option key={y}>{y}</option>)}
              </select>
            </div>
          </div>
          {createMutation.isError && (
            <p className="text-error text-body-sm">
              {(createMutation.error as any)?.response?.data?.message ?? t('payroll.createError')}
            </p>
          )}
        </div>
      </Modal>
    </div>
  )
}
