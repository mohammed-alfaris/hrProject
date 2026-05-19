import React, { useState } from 'react'
import { useParams, useNavigate } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { Avatar } from '../../../components/ui/Avatar'
import { EmployeeStatusBadge } from '../../../components/ui/Badge'
import { Modal } from '../../../components/ui/Modal'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { employeeService } from '../../../services/employees'
import type { ApiAdjustment } from '../../../services/employees'
import { attendanceService } from '../../../services/attendance'
import { leavesService, earlyLeavesService, type EarlyLeaveRequest } from '../../../services/leaves'
import { useAuthStore } from '../../../store/authStore'

const TABS = ['personal', 'contract', 'salary', 'adjustments', 'leaveHistory', 'attendance'] as const
type Tab = typeof TABS[number]

const MONTHS = [1,2,3,4,5,6,7,8,9,10,11,12]

// Attendance helpers — mirrors logic from AttendanceLogsPage
const DAILY_GRACE_MIN = 5
const MIN_LATE_DAYS_RULE4 = 7   // > 6

function computeMissingMin(r: { lateMinutes?: number | null; checkOutLateMinutes?: number | null }): number {
  return Math.max(0, r.lateMinutes ?? 0) + Math.max(0, -(r.checkOutLateMinutes ?? 0))
}
function workingDaysInMonth(year: number, monthIdx0: number, bitmask = 31): number {
  const last = new Date(Date.UTC(year, monthIdx0 + 1, 0)).getUTCDate()
  let n = 0
  for (let i = 1; i <= last; i++) {
    const dow = new Date(Date.UTC(year, monthIdx0, i)).getUTCDay()
    if (bitmask & (1 << dow)) n++
  }
  return n
}
type MonthlyKind = 'present' | 'withinGrace' | 'late' | 'exceeded' | 'lateAndExceeded'
function classifyMonthly(missing: number, lateDaysCount: number, monthlyLimit: number): MonthlyKind {
  const lateDaysOver = lateDaysCount > MIN_LATE_DAYS_RULE4 - 1
  const excessOver = missing > monthlyLimit
  if (lateDaysOver && excessOver) return 'lateAndExceeded'
  if (excessOver) return 'exceeded'
  if (lateDaysOver) return 'late'
  if (missing > 0) return 'withinGrace'
  return 'present'
}
const MONTHLY_KIND_COLOR: Record<MonthlyKind, string> = {
  present:          'bg-green-100 text-green-700',
  withinGrace:      'bg-yellow-100 text-yellow-800',
  late:             'bg-orange-100 text-orange-700',
  exceeded:         'bg-red-100 text-red-700',
  lateAndExceeded:  'bg-purple-200 text-purple-800 font-semibold',
}
const MONTHLY_KIND_KEY: Record<MonthlyKind, string> = {
  present:          'attendance.pill.present',
  withinGrace:      'attendance.pill.withinGrace',
  late:             'attendance.pill.late',
  exceeded:         'attendance.pill.exceeded',
  lateAndExceeded:  'attendance.pill.lateAndExceeded',
}

function Field({ label, value, numeric }: { label: string; value?: string | null; numeric?: boolean }) {
  if (!value) return null
  return (
    <div>
      <p className="text-label-sm text-on-surface-variant uppercase tracking-wider mb-0.5">{label}</p>
      <p className={`text-body-sm text-on-surface font-medium ${numeric ? 'numeric' : ''}`}>{value}</p>
    </div>
  )
}

export function EmployeeProfilePage() {
  const { id } = useParams<{ id: string }>()
  const navigate = useNavigate()
  const { t } = useTranslation()
  const qc = useQueryClient()
  const user = useAuthStore(s => s.user)
  const canTerminate = user?.role === 'SuperAdmin' || user?.role === 'HRAdmin'
  const [activeTab, setActiveTab] = useState<Tab>('personal')
  const [salaryModalOpen, setSalaryModalOpen] = useState(false)
  const [newBasic, setNewBasic] = useState('')
  const [newSscDeclared, setNewSscDeclared] = useState('')
  const [newEffective, setNewEffective] = useState('')

  // Terminate state
  const [terminateModalOpen, setTerminateModalOpen] = useState(false)
  const [terminationDate, setTerminationDate] = useState('')
  const [terminationReason, setTerminationReason] = useState('')
  const [encashLeave, setEncashLeave] = useState(false)
  const [terminateResult, setTerminateResult] = useState<{ eosGratuity: number; leaveEncashment: number; totalPayout: number; currency: string } | null>(null)

  // Adjustments state
  const [adjModalOpen, setAdjModalOpen] = useState(false)
  const [adjType, setAdjType] = useState<'Bonus' | 'Deduction'>('Bonus')
  const [adjNameAr, setAdjNameAr] = useState('')
  const [adjNameEn, setAdjNameEn] = useState('')
  const [adjAmount, setAdjAmount] = useState('')
  const [adjMonth, setAdjMonth] = useState(new Date().getMonth() + 1)
  const [adjYear, setAdjYear] = useState(new Date().getFullYear())
  const [adjRecurring, setAdjRecurring] = useState(false)
  const [adjNotes, setAdjNotes] = useState('')
  const [attMonth, setAttMonth] = useState(new Date().getMonth() + 1)
  const [attYear, setAttYear] = useState(new Date().getFullYear())
  const [attGranularity, setAttGranularity] = useState<'daily' | 'monthly'>('daily')

  const { data: emp, isLoading } = useQuery({
    queryKey: ['employee', id],
    queryFn: () => employeeService.get(id!),
    enabled: !!id,
  })

  const { data: adjustments = [] } = useQuery({
    queryKey: ['adjustments', id],
    queryFn: () => employeeService.getAdjustments(id!),
    enabled: !!id,
  })

  const { data: attData, isLoading: attLoading } = useQuery({
    queryKey: ['attendance-profile', id, attMonth, attYear],
    queryFn: () => {
      const from = `${attYear}-${String(attMonth).padStart(2, '0')}-01`
      const lastDay = new Date(attYear, attMonth, 0).getDate()
      const to = `${attYear}-${String(attMonth).padStart(2, '0')}-${lastDay}`
      return attendanceService.list({ employeeId: id!, from, to, pageSize: 50 })
    },
    enabled: !!id && activeTab === 'attendance' && attGranularity === 'daily',
  })

  // Yearly attendance for the monthly-aggregation view
  const { data: yearAttData, isLoading: yearAttLoading } = useQuery({
    queryKey: ['attendance-profile-year', id, attYear],
    queryFn: () => attendanceService.list({
      employeeId: id!,
      from: `${attYear}-01-01`,
      to: `${attYear}-12-31`,
      pageSize: 500,
    }),
    enabled: !!id && activeTab === 'attendance' && attGranularity === 'monthly',
  })

  // Year credits (for monthly + daily subtraction)
  const { data: yearCredits = [] } = useQuery({
    queryKey: ['attendance-credits-profile', id, attYear],
    queryFn: () => attendanceService.getCredits({ from: `${attYear}-01-01`, to: `${attYear}-12-31` }),
    enabled: !!id && activeTab === 'attendance',
  })

  // Departments — for the WorkDays bitmask
  const { data: depts } = useQuery({
    queryKey: ['departments'],
    queryFn: () => employeeService.getDepartments(),
    enabled: activeTab === 'attendance',
  })

  // Leave balance for the leaveHistory tab
  const { data: leaveBalances = [] } = useQuery({
    queryKey: ['leave-balance', id, attYear],
    queryFn: () => leavesService.getBalance(id!, attYear),
    enabled: !!id && activeTab === 'leaveHistory',
  })

  // Leave request history
  const { data: leaveReqs } = useQuery({
    queryKey: ['leave-requests-emp', id],
    queryFn: () => leavesService.listRequests({ employeeId: id!, pageSize: 50 }),
    enabled: !!id && activeTab === 'leaveHistory',
  })

  // مغادرة (early-leave) request history for this employee
  const { data: earlyLeaves } = useQuery({
    queryKey: ['early-leaves-emp', id],
    queryFn: () => earlyLeavesService.listForEmployee(id!),
    enabled: !!id && activeTab === 'leaveHistory',
  })

  const addAdjMutation = useMutation({
    mutationFn: () => employeeService.addAdjustment(id!, {
      type: adjType,
      nameAr: adjNameAr,
      nameEn: adjNameEn,
      amount: parseFloat(adjAmount),
      applicableMonth: adjRecurring ? null : adjMonth,
      applicableYear: adjRecurring ? null : adjYear,
      isRecurring: adjRecurring,
      notes: adjNotes || null,
    }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['adjustments', id] })
      setAdjModalOpen(false)
      setAdjNameAr(''); setAdjNameEn(''); setAdjAmount(''); setAdjNotes('')
      setAdjRecurring(false); setAdjType('Bonus')
    },
  })

  const deleteAdjMutation = useMutation({
    mutationFn: (adjId: string) => employeeService.deleteAdjustment(id!, adjId),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['adjustments', id] }),
  })

  const addSalaryMutation = useMutation({
    mutationFn: () => employeeService.addSalary(id!, {
      basicSalary: parseFloat(newBasic),
      sscDeclaredSalary: newSscDeclared ? parseFloat(newSscDeclared) : null,
      effectiveFrom: newEffective,
      allowances: [],
    }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['employee', id] })
      qc.invalidateQueries({ queryKey: ['payslip-history', id] })
      setSalaryModalOpen(false)
      setNewBasic('')
      setNewSscDeclared('')
      setNewEffective('')
    },
  })

  const terminateMutation = useMutation({
    mutationFn: () => employeeService.terminate(id!, {
      terminationDate,
      reason: terminationReason || undefined,
      encashUnusedAnnualLeave: encashLeave,
    }),
    onSuccess: (data) => setTerminateResult(data),
  })

  const closeTerminateModal = () => {
    if (terminateResult) {
      qc.invalidateQueries({ queryKey: ['employee', id] })
      navigate('/employees')
    }
    setTerminateModalOpen(false)
    setTerminateResult(null)
    setTerminationDate('')
    setTerminationReason('')
    setEncashLeave(false)
    terminateMutation.reset()
  }

  if (isLoading) return <div className="flex justify-center py-24"><LoadingSpinner /></div>
  if (!emp) return <div className="py-24 text-center text-on-surface-variant">{t('employees.profile.notFound')}</div>

  const fullName = `${emp.firstNameEn} ${emp.lastNameEn}`

  // Sort salary structures chronologically
  const salaryHistory = [...(emp.salaryStructures ?? [])].sort(
    (a, b) => new Date(a.effectiveFrom).getTime() - new Date(b.effectiveFrom).getTime(),
  )

  // Derive SSC declared salary per year (same logic as backend)
  function getSscDeclaredForYear(year: number) {
    const yearStart = new Date(`${year}-01-01`)
    const beforeYearStart = salaryHistory.filter(
      (s) => new Date(s.effectiveFrom) <= yearStart,
    )
    const struct = beforeYearStart.length > 0
      ? beforeYearStart[beforeYearStart.length - 1]   // latest before Jan 1
      : salaryHistory[0]                               // hired mid-year → first salary
    return struct?.basicSalary
  }

  const years = [...new Set(salaryHistory.map((s) => new Date(s.effectiveFrom).getFullYear())
    .concat(new Date().getFullYear()))]
    .sort()

  return (
    <div className="space-y-6">
      {/* Back */}
      <button onClick={() => navigate('/employees')} className="btn-ghost -ms-2">
        <span className="material-symbols-outlined text-xl">arrow_back</span>
        {t('employees.profile.backToDirectory')}
      </button>

      {/* Profile header */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-6">
        <div className="flex flex-col sm:flex-row items-start sm:items-center gap-5">
          <Avatar name={fullName} photoUrl={emp.photoUrl} size="lg" />
          <div className="flex-1 min-w-0">
            <div className="flex items-center gap-3 flex-wrap">
              <h1 className="text-h2 text-on-surface">{fullName}</h1>
              <EmployeeStatusBadge status={emp.status} />
            </div>
            <p className="text-body-sm text-on-surface-variant mt-0.5">
              {emp.jobTitle?.name} · {emp.department?.name} · {emp.branch?.name}
            </p>
            <p className="text-body-sm text-on-surface-variant mt-0.5">
              {emp.employeeCode} · Hired {emp.hireDate}
            </p>
          </div>
          <div className="flex gap-2 flex-shrink-0 flex-wrap">
            <button
              onClick={() => navigate(`/employees/${emp.id}/payslips`)}
              className="btn-secondary"
            >
              <span className="material-symbols-outlined text-base">receipt_long</span>
              {t('employees.profile.allPayslips')}
            </button>
            <button onClick={() => navigate(`/employees/${emp.id}/edit`)} className="btn-secondary">
              <span className="material-symbols-outlined text-base">edit</span>
              {t('common.edit')}
            </button>
            {canTerminate && emp.status === 'Active' && (
              <button onClick={() => setTerminateModalOpen(true)} className="btn-danger">
                <span className="material-symbols-outlined text-base">person_remove</span>
                {t('employees.terminate.button')}
              </button>
            )}
          </div>
        </div>
      </div>

      {/* Tabs */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 overflow-hidden">
        <div className="flex border-b border-outline-variant/30 overflow-x-auto">
          {TABS.map((tab) => (
            <button
              key={tab}
              onClick={() => setActiveTab(tab)}
              className={`px-5 py-3.5 text-label-md whitespace-nowrap transition-colors border-b-2 ${
                activeTab === tab
                  ? 'border-primary-container text-primary-container'
                  : 'border-transparent text-on-surface-variant hover:text-on-surface hover:bg-surface-container/50'
              }`}
            >
              {t(`employees.tabs.${tab}`)}
            </button>
          ))}
        </div>

        <div className="p-6">

          {/* ── Personal ── */}
          {activeTab === 'personal' && (
            <div className="grid sm:grid-cols-2 lg:grid-cols-3 gap-6">
              <Field label={t('employees.form.firstNameEn')} value={emp.firstNameEn} />
              <Field label={t('employees.form.lastNameEn')} value={emp.lastNameEn} />
              <Field label={t('employees.form.firstNameAr')} value={emp.firstNameAr} />
              <Field label={t('employees.form.lastNameAr')} value={emp.lastNameAr} />
              <Field label={t('employees.columns.nationalId')} value={emp.nationalId} numeric />
              <Field label={t('employees.columns.sscNumber')} value={emp.sscNumber} numeric />
              <Field label={t('employees.columns.phone')} value={emp.phone} />
              <Field label={t('employees.columns.email')} value={emp.email} />
              <Field label={t('employees.columns.hireDate')} value={emp.hireDate} />
              <Field label={t('employees.columns.department')} value={emp.department?.name} />
              <Field label={t('employees.columns.jobTitle')} value={emp.jobTitle?.name} />
              <Field label={t('employees.columns.manager')} value={emp.manager?.displayName ?? '—'} />
              {emp.maritalStatus === 'Married' && (
                <Field label={t('employees.columns.spouseStatus')}
                  value={emp.isSpouseWorking ? t('employees.form.spouseWorking') : t('employees.form.spouseNotWorking')} />
              )}
              <Field label={t('employees.form.addressLine')} value={emp.addressLine ?? '—'} />
              <Field label={t('employees.form.bankIban')} value={emp.bankIban ?? '—'} numeric />
            </div>
          )}

          {/* ── Contract ── */}
          {activeTab === 'contract' && (
            <div className="space-y-4">
              {(emp.contracts ?? []).length === 0 ? (
                <p className="text-on-surface-variant text-body-sm">{t('employees.profile.noContracts')}</p>
              ) : (
                (emp.contracts ?? []).map((c) => (
                  <div key={c.id} className="p-4 rounded-xl border border-outline-variant/30 bg-surface-container-low">
                    <div className="flex items-center justify-between mb-3">
                      <p className="font-semibold text-on-surface">{t('employees.columns.contract')}</p>
                      <span className={`badge ${c.isActive ? 'badge-success' : 'badge-default'}`}>
                        {c.isActive ? t('common.active') : t('employees.profile.ended')}
                      </span>
                    </div>
                    <div className="grid sm:grid-cols-3 gap-4">
                      <Field label={t('employees.columns.type')} value={c.type} />
                      <Field label={t('employees.columns.startDate')} value={c.startDate} />
                      <Field label={t('employees.columns.endDate') ?? 'End Date'} value={c.endDate ?? t('employees.profile.openEnded')} />
                      {c.probationEnd && <Field label={t('employees.columns.probationEnd')} value={c.probationEnd} />}
                    </div>
                  </div>
                ))
              )}
            </div>
          )}

          {/* ── Salary ── */}
          {activeTab === 'salary' && (
            <div className="space-y-6">

              {/* ── How SSC base is determined ── */}
              <div className="bg-amber-50 border border-amber-200 rounded-xl p-4 flex items-start gap-3">
                <span className="material-symbols-outlined text-amber-600 mt-0.5 flex-shrink-0">info</span>
                <div className="text-body-sm">
                  <p className="font-semibold text-on-surface mb-1">{t('employees.profile.sscExplainerTitle')}</p>
                  <p className="text-on-surface-variant">
                    {t('employees.profile.sscExplainerText')}
                  </p>
                </div>
              </div>

              {/* ── SSC base per year ── */}
              <div className="grid sm:grid-cols-3 gap-3">
                {years.map((yr) => {
                  const declared = getSscDeclaredForYear(yr)
                  const currentSalary = salaryHistory
                    .filter((s) => new Date(s.effectiveFrom).getFullYear() <= yr)
                    .at(-1)?.basicSalary
                  const isFrozen = declared !== undefined && currentSalary !== undefined && currentSalary > declared
                  return (
                    <div key={yr} className={`rounded-xl border p-4 ${isFrozen ? 'bg-amber-50 border-amber-200' : 'bg-surface-container-low border-outline-variant/30'}`}>
                      <p className="text-label-sm text-on-surface-variant uppercase tracking-wider mb-1">{t('employees.profile.sscBaseYear', { year: yr })}</p>
                      <p className="numeric text-h3 font-bold text-on-surface">{declared?.toFixed(3) ?? '—'} JOD</p>
                      {isFrozen && (
                        <p className="text-xs text-amber-700 mt-1 flex items-center gap-1">
                          <span className="material-symbols-outlined text-sm">lock</span>
                          {t('employees.profile.sscFrozenLabel')} {currentSalary?.toFixed(3)}
                        </p>
                      )}
                    </div>
                  )
                })}
              </div>

              {/* ── Salary history timeline ── */}
              <div>
                <div className="flex items-center justify-between mb-3">
                  <p className="font-semibold text-on-surface">{t('employees.profile.salaryHistory')}</p>
                  <button className="btn-primary text-sm py-1.5" onClick={() => setSalaryModalOpen(true)}>
                    <span className="material-symbols-outlined text-base">add</span>
                    {t('employees.profile.addSalaryChange')}
                  </button>
                </div>

                {salaryHistory.length === 0 ? (
                  <p className="text-on-surface-variant text-body-sm">{t('employees.profile.noSalaryRecords')}</p>
                ) : (
                  <div className="space-y-2">
                    {[...salaryHistory].reverse().map((s, i) => {
                      const isFirst = i === salaryHistory.length - 1
                      const isCurrent = s.isCurrent
                      return (
                        <div
                          key={s.id}
                          className={`flex items-center justify-between p-4 rounded-xl border ${
                            isCurrent
                              ? 'border-primary-container/40 bg-primary-container/5'
                              : 'border-outline-variant/30 bg-surface-container-low'
                          }`}
                        >
                          <div className="flex items-center gap-3">
                            <div className={`w-2.5 h-2.5 rounded-full flex-shrink-0 ${isCurrent ? 'bg-primary-container' : 'bg-outline-variant'}`} />
                            <div>
                              <p className="numeric font-bold text-on-surface text-body-sm">
                                {s.basicSalary.toFixed(3)} JOD / month
                              </p>
                              <p className="text-xs text-on-surface-variant">
                                Effective from {s.effectiveFrom}
                                {isFirst && ` (${t('employees.profile.hireDateLabel')})`}
                              </p>
                            </div>
                          </div>
                          <div className="flex items-center gap-2">
                            {isCurrent && <span className="badge badge-success">{t('employees.profile.currentBadge')}</span>}
                            {!isCurrent && <span className="badge badge-default text-xs">{t('employees.profile.previousBadge')}</span>}
                          </div>
                        </div>
                      )
                    })}
                  </div>
                )}
              </div>

              {/* ── View all payslips CTA ── */}
              <button
                onClick={() => navigate(`/employees/${emp.id}/payslips`)}
                className="w-full btn-secondary justify-center py-3 text-body-sm"
              >
                <span className="material-symbols-outlined text-base">receipt_long</span>
                {t('employees.profile.viewAllPayslips')} ({salaryHistory.length > 0 ? t('employees.profile.withSscBreakdown') : t('employees.profile.noSalaryData')})
              </button>
            </div>
          )}

          {/* ── Adjustments ── */}
          {activeTab === 'adjustments' && (
            <div className="space-y-4">
              <div className="flex items-center justify-between">
                <p className="font-semibold text-on-surface">{t('employees.adjustments.title')}</p>
                <button className="btn-primary text-sm py-1.5" onClick={() => setAdjModalOpen(true)}>
                  <span className="material-symbols-outlined text-base">add</span>
                  {t('employees.adjustments.add')}
                </button>
              </div>

              {adjustments.length === 0 ? (
                <p className="text-on-surface-variant text-body-sm py-8 text-center">{t('employees.adjustments.empty')}</p>
              ) : (
                <div className="overflow-x-auto">
                  <table className="w-full text-body-sm">
                    <thead>
                      <tr className="border-b border-outline-variant/30">
                        <th className="text-start py-2 px-3 text-on-surface-variant font-medium">{t('employees.adjustments.type')}</th>
                        <th className="text-start py-2 px-3 text-on-surface-variant font-medium">{t('common.name')}</th>
                        <th className="text-end py-2 px-3 text-on-surface-variant font-medium">{t('employees.adjustments.amount')}</th>
                        <th className="text-start py-2 px-3 text-on-surface-variant font-medium">{t('employees.adjustments.period')}</th>
                        <th className="py-2 px-3" />
                      </tr>
                    </thead>
                    <tbody>
                      {adjustments.map((adj: ApiAdjustment) => (
                        <tr key={adj.id} className="border-b border-outline-variant/20 hover:bg-surface-container/40">
                          <td className="py-2.5 px-3">
                            <span className={`badge ${adj.type === 'Bonus' ? 'badge-success' : 'badge-error'}`}>
                              {adj.type === 'Bonus' ? t('employees.adjustments.bonus') : t('employees.adjustments.deduction')}
                            </span>
                          </td>
                          <td className="py-2.5 px-3 text-on-surface font-medium">
                            {t('common.languageCode') === 'ar' ? adj.nameAr : adj.nameEn}
                          </td>
                          <td className={`py-2.5 px-3 text-end numeric font-semibold ${adj.type === 'Bonus' ? 'text-success' : 'text-error'}`}>
                            {adj.type === 'Bonus' ? '+' : '−'}{adj.amount.toFixed(3)} JOD
                          </td>
                          <td className="py-2.5 px-3 text-on-surface-variant">
                            {adj.isRecurring
                              ? t('employees.adjustments.recurring')
                              : `${adj.applicableMonth}/${adj.applicableYear}`}
                          </td>
                          <td className="py-2.5 px-3">
                            <button
                              onClick={() => deleteAdjMutation.mutate(adj.id)}
                              disabled={deleteAdjMutation.isPending}
                              className="btn-ghost p-1 text-error hover:bg-error/10"
                            >
                              <span className="material-symbols-outlined text-base">delete</span>
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}
            </div>
          )}

          {/* ── Leave History ── */}
          {activeTab === 'leaveHistory' && (() => {
            const annual = leaveBalances.find(b => b.leaveType.code === 'ANNUAL')
            const sick = leaveBalances.find(b => b.leaveType.code === 'SICK')
            const fmtDays = (d: number) => {
              const totalMin = Math.round(d * 480)
              const h = Math.floor(totalMin / 60)
              const m = totalMin % 60
              return m === 0 ? `${d} ${t('common.days')}` : `${d} ${t('common.days')} (${h}h ${m}m)`
            }
            return (
              <div className="space-y-5">
                {/* Year selector */}
                <div className="flex items-center gap-3">
                  <label className="text-label-md text-on-surface-variant">{t('common.year')}</label>
                  <select className="input-field w-28" value={attYear} onChange={e => setAttYear(+e.target.value)}>
                    {[2024, 2025, 2026].map(y => <option key={y}>{y}</option>)}
                  </select>
                </div>

                {/* Balance cards */}
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                  {[{ label: t('leaves.types.ANNUAL'), bal: annual, icon: 'event_available', color: 'text-primary bg-primary/10' },
                    { label: t('leaves.types.SICK'),   bal: sick,   icon: 'medical_services', color: 'text-warning bg-warning/10' }].map((row) => (
                    <div key={row.label} className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-5">
                      <div className="flex items-center gap-3 mb-3">
                        <div className={`w-10 h-10 rounded-lg flex items-center justify-center ${row.color}`}>
                          <span className="material-symbols-outlined">{row.icon}</span>
                        </div>
                        <div>
                          <p className="text-label-md text-on-surface-variant">{row.label}</p>
                          {!row.bal && <p className="text-body-sm text-on-surface-variant">—</p>}
                        </div>
                      </div>
                      {row.bal && (
                        <div className="grid grid-cols-3 gap-2 text-center">
                          <div className="p-2 rounded-md bg-surface-container-low">
                            <p className="text-h3 font-bold text-on-surface numeric">{row.bal.entitledDays}</p>
                            <p className="text-label-sm text-on-surface-variant">{t('leaves.balances.entitled')}</p>
                          </div>
                          <div className="p-2 rounded-md bg-error/5">
                            <p className="text-h3 font-bold text-error numeric">{row.bal.usedDays}</p>
                            <p className="text-label-sm text-on-surface-variant">{t('leaves.balances.used')}</p>
                          </div>
                          <div className="p-2 rounded-md bg-success/5">
                            <p className="text-h3 font-bold text-success numeric">{row.bal.remainingDays}</p>
                            <p className="text-label-sm text-on-surface-variant">{t('leaves.balances.remaining')}</p>
                          </div>
                        </div>
                      )}
                      {row.bal && (
                        <p className="text-label-sm text-on-surface-variant mt-2 text-center">
                          {fmtDays(row.bal.remainingDays)} {t('common.remaining')}
                        </p>
                      )}
                    </div>
                  ))}
                </div>

                {/* Request history */}
                <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 overflow-hidden">
                  <p className="px-5 py-3 text-label-md font-semibold text-on-surface border-b border-outline-variant/20">
                    {t('leaves.title')}
                  </p>
                  {!leaveReqs?.items.length ? (
                    <p className="py-10 text-center text-on-surface-variant text-body-sm">{t('leaves.noRequests')}</p>
                  ) : (
                    <table className="w-full text-body-sm">
                      <thead>
                        <tr className="bg-surface-container-low border-b border-outline-variant/30">
                          {['type','dates','days','status'].map(h => (
                            <th key={h} className="py-3 px-4 text-center text-label-sm text-on-surface-variant font-semibold uppercase">{t(`leaves.columns.${h}`)}</th>
                          ))}
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-outline-variant/20">
                        {leaveReqs.items.map(lr => (
                          <tr key={lr.id} className="hover:bg-surface-container/40 transition-colors">
                            <td className="px-4 py-3 text-center text-on-surface">{lr.leaveType.name}</td>
                            <td className="px-4 py-3 text-center text-on-surface-variant numeric" dir="ltr">{lr.startDate} → {lr.endDate}</td>
                            <td className="px-4 py-3 text-center numeric font-semibold text-on-surface">{lr.daysRequested}</td>
                            <td className="px-4 py-3 text-center">
                              <span className={`px-2.5 py-1 rounded-full text-label-sm font-medium ${
                                lr.status === 'Approved' ? 'bg-success/10 text-success'
                                : lr.status === 'Rejected' ? 'bg-error/10 text-error'
                                : 'bg-warning/10 text-warning'
                              }`}>
                                {t(`leaves.statuses.${lr.status}`)}
                              </span>
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  )}
                </div>

                {/* Early-leave (مغادرة) history */}
                <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 overflow-hidden">
                  <p className="px-5 py-3 text-label-md font-semibold text-on-surface border-b border-outline-variant/20">
                    {t('earlyLeaves.title')}
                  </p>
                  {!earlyLeaves?.length ? (
                    <p className="py-10 text-center text-on-surface-variant text-body-sm">{t('earlyLeaves.noRequests')}</p>
                  ) : (
                    <table className="w-full text-body-sm">
                      <thead>
                        <tr className="bg-surface-container-low border-b border-outline-variant/30">
                          {['date','time','minutes','reason','status'].map(h => (
                            <th key={h} className="py-3 px-4 text-center text-label-sm text-on-surface-variant font-semibold uppercase">{t(`earlyLeaves.columns.${h}`)}</th>
                          ))}
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-outline-variant/20">
                        {earlyLeaves.map((er: EarlyLeaveRequest) => {
                          const fmtTime = (s: string) => s?.slice(0, 5)
                          const statusCls =
                            er.status === 'Approved' ? 'bg-success/10 text-success'
                            : er.status === 'Rejected' ? 'bg-error/10 text-error'
                            : er.status === 'Cancelled' ? 'bg-on-surface-variant/10 text-on-surface-variant'
                            : er.status === 'PendingHr' ? 'bg-warning/10 text-warning'
                            : 'bg-primary/10 text-primary'
                          return (
                            <tr key={er.id} className="hover:bg-surface-container/40 transition-colors">
                              <td className="px-4 py-3 text-center text-on-surface-variant numeric" dir="ltr">{er.date}</td>
                              <td className="px-4 py-3 text-center text-on-surface-variant numeric" dir="ltr">{fmtTime(er.startTime)} → {fmtTime(er.endTime)}</td>
                              <td className="px-4 py-3 text-center numeric font-semibold text-on-surface">{er.minutes}</td>
                              <td className="px-4 py-3 text-center text-on-surface-variant">{er.reason ?? '—'}</td>
                              <td className="px-4 py-3 text-center">
                                <span className={`px-2.5 py-1 rounded-full text-label-sm font-medium ${statusCls}`}>
                                  {t(`earlyLeaves.statuses.${er.status}`)}
                                </span>
                              </td>
                            </tr>
                          )
                        })}
                      </tbody>
                    </table>
                  )}
                </div>
              </div>
            )
          })()}

          {/* ── Attendance ── */}
          {activeTab === 'attendance' && (
            <div className="space-y-4">
              {/* Granularity + filters */}
              <div className="flex items-center gap-3 flex-wrap">
                <div className="inline-flex rounded-full bg-surface-container-low p-1 gap-1">
                  {(['daily', 'monthly'] as const).map(g => (
                    <button
                      key={g}
                      onClick={() => setAttGranularity(g)}
                      className={`px-4 py-1 rounded-full text-label-md font-medium transition-colors ${
                        attGranularity === g ? 'bg-white text-on-surface shadow-sm' : 'text-on-surface-variant hover:text-on-surface'
                      }`}
                    >
                      {t(`attendance.granularity.${g}`)}
                    </button>
                  ))}
                </div>
                {attGranularity === 'daily' && (
                  <select className="input-field w-36" value={attMonth} onChange={e => setAttMonth(+e.target.value)}>
                    {[1,2,3,4,5,6,7,8,9,10,11,12].map(m => (
                      <option key={m} value={m}>
                        {new Date(2000, m - 1).toLocaleString('en', { month: 'long' })}
                      </option>
                    ))}
                  </select>
                )}
                <select className="input-field w-28" value={attYear} onChange={e => setAttYear(+e.target.value)}>
                  {[2024, 2025, 2026].map(y => <option key={y}>{y}</option>)}
                </select>
              </div>

              {attGranularity === 'monthly' && (() => {
                if (yearAttLoading) return <div className="py-10 flex justify-center"><LoadingSpinner /></div>
                const items = yearAttData?.items ?? []
                // Department bitmask
                const dept = depts?.find(d => d.id === emp?.department?.id)
                const bits = dept?.workDays ?? 31
                // Credits map: date → minutes credited that day
                const creditByDate = new Map<string, number>()
                for (const c of yearCredits) creditByDate.set(c.date, (creditByDate.get(c.date) ?? 0) + c.minutes)
                const effective = (r: { date: string; lateMinutes?: number | null; checkOutLateMinutes?: number | null }) =>
                  Math.max(0, computeMissingMin(r) - (creditByDate.get(r.date) ?? 0))

                // Aggregate per month
                const byMonth = new Map<number, { days: number; missing: number; lateDays: number }>()
                for (let m = 1; m <= 12; m++) byMonth.set(m, { days: 0, missing: 0, lateDays: 0 })
                for (const r of items) {
                  const m = Number(r.date.slice(5, 7))
                  const slot = byMonth.get(m)!
                  const eff = effective(r)
                  slot.days++
                  slot.missing += eff
                  if (eff > DAILY_GRACE_MIN) slot.lateDays++
                }

                return (
                  <>
                    {/* Status legend */}
                    <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-3 flex flex-col gap-2">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="text-label-md text-on-surface-variant me-1">{t('attendance.legend.title')}</span>
                        {(['present','withinGrace','late','exceeded','lateAndExceeded'] as MonthlyKind[]).map(k => (
                          <span key={k} title={t(`attendance.pillDesc.${k}`)} className={`px-2.5 py-1 rounded-full text-label-sm cursor-help ${MONTHLY_KIND_COLOR[k]}`}>
                            {t(MONTHLY_KIND_KEY[k])}
                          </span>
                        ))}
                      </div>
                      <span className="text-label-sm text-on-surface-variant">{t('attendance.legend.limitNote')}</span>
                    </div>

                    <div className="overflow-x-auto rounded-xl border border-outline-variant/30">
                      <table className="w-full text-body-sm">
                        <thead>
                          <tr className="bg-surface-container-low border-b border-outline-variant/30">
                            {[t('common.month'), t('attendance.summary.checkedIn'), t('attendance.columns.missingMin'), t('attendance.columns.lateDays'), t('attendance.columns.monthStatus')].map(h => (
                              <th key={h} className="py-3 px-4 text-center text-label-sm text-on-surface-variant font-semibold uppercase">{h}</th>
                            ))}
                          </tr>
                        </thead>
                        <tbody className="divide-y divide-outline-variant/20">
                          {[...byMonth.entries()].map(([m, agg]) => {
                            const monthName = new Date(2000, m - 1).toLocaleString('en', { month: 'long' })
                            if (agg.days === 0) return (
                              <tr key={m} className="hover:bg-surface-container/40 transition-colors">
                                <td className="px-4 py-3 text-center text-on-surface font-medium">{monthName}</td>
                                <td className="px-4 py-3 text-center text-on-surface-variant numeric" colSpan={4}>—</td>
                              </tr>
                            )
                            const monthlyLimit = DAILY_GRACE_MIN * workingDaysInMonth(attYear, m - 1, bits)
                            const kind = classifyMonthly(agg.missing, agg.lateDays, monthlyLimit)
                            const missingCls = agg.missing === 0 ? 'text-success' : agg.missing > monthlyLimit ? 'text-error' : 'text-warning'
                            return (
                              <tr key={m} className="hover:bg-surface-container/40 transition-colors">
                                <td className="px-4 py-3 text-center text-on-surface font-medium">{monthName}</td>
                                <td className="px-4 py-3 text-center numeric text-on-surface">{agg.days}</td>
                                <td className={`px-4 py-3 text-center numeric font-semibold ${missingCls}`}>{agg.missing} {t('attendance.adj.minutes')}</td>
                                <td className={`px-4 py-3 text-center numeric font-semibold ${agg.lateDays > 0 ? 'text-warning' : 'text-on-surface-variant'}`}>
                                  {agg.lateDays > 0 ? `${agg.lateDays} ${t('common.days')}` : '—'}
                                </td>
                                <td className="px-4 py-3 text-center">
                                  <span className={`px-2.5 py-1 rounded-full text-label-sm font-medium ${MONTHLY_KIND_COLOR[kind]}`}>
                                    {t(MONTHLY_KIND_KEY[kind])}
                                  </span>
                                </td>
                              </tr>
                            )
                          })}
                        </tbody>
                      </table>
                    </div>
                  </>
                )
              })()}

              {attGranularity === 'daily' && (attLoading ? (
                <div className="py-10 flex justify-center"><LoadingSpinner /></div>
              ) : !attData?.items.length ? (
                <div className="py-10 text-center text-on-surface-variant text-body-sm">
                  <span className="material-symbols-outlined text-4xl mb-2 block">fingerprint</span>
                  {t('attendance.noRecords')}
                </div>
              ) : (
                <div className="overflow-x-auto rounded-xl border border-outline-variant/30">
                  <table className="w-full text-body-sm">
                    <thead>
                      <tr className="bg-surface-container-low border-b border-outline-variant/30">
                        <th className="py-3 px-4 text-center text-label-sm text-on-surface-variant font-semibold uppercase">{t('attendance.columns.date')}</th>
                        <th className="py-3 px-4 text-center text-label-sm text-on-surface-variant font-semibold uppercase">{t('attendance.columns.checkIn')}</th>
                        <th className="py-3 px-4 text-center text-label-sm text-on-surface-variant font-semibold uppercase">{t('attendance.columns.checkOut')}</th>
                        <th className="py-3 px-4 text-center text-label-sm text-on-surface-variant font-semibold uppercase">{t('attendance.columns.missingMin')}</th>
                        <th className="py-3 px-4 text-center text-label-sm text-on-surface-variant font-semibold uppercase">{t('attendance.status')}</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-outline-variant/20">
                      {attData.items.map(rec => {
                        const inTime = rec.checkInAt ? new Date(rec.checkInAt) : null
                        const outTime = rec.checkOutAt ? new Date(rec.checkOutAt) : null
                        const fmt = (d: Date) => d.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false })
                        const dateStr = new Date(rec.date).toLocaleDateString('en', { weekday: 'short', day: 'numeric', month: 'short' })
                        const credit = yearCredits.filter(c => c.date === rec.date && c.employeeId === id).reduce((s, c) => s + c.minutes, 0)
                        const eff = Math.max(0, computeMissingMin(rec) - credit)
                        const missingCls = eff < DAILY_GRACE_MIN ? 'text-success' : eff === DAILY_GRACE_MIN ? 'text-warning' : 'text-error'
                        const pillCls = eff > DAILY_GRACE_MIN ? 'bg-red-100 text-red-700'
                                      : eff > 0 ? 'bg-yellow-100 text-yellow-800'
                                      : 'bg-green-100 text-green-700'
                        const pillKey = eff > DAILY_GRACE_MIN ? 'attendance.pill.lateDaily'
                                      : eff > 0 ? 'attendance.pill.withinGrace'
                                      : 'attendance.pill.present'
                        return (
                          <tr key={rec.id} className="hover:bg-surface-container/40 transition-colors">
                            <td className="px-4 py-3 text-center text-on-surface font-medium" dir="ltr">{dateStr}</td>
                            <td className="px-4 py-3 text-center numeric text-on-surface" dir="ltr">{inTime ? fmt(inTime) : '—'}</td>
                            <td className="px-4 py-3 text-center numeric text-on-surface" dir="ltr">{outTime ? fmt(outTime) : '—'}</td>
                            <td className={`px-4 py-3 text-center numeric font-semibold ${missingCls}`}>{eff} {t('attendance.adj.minutes')}</td>
                            <td className="px-4 py-3 text-center">
                              <span className={`px-2.5 py-1 rounded-full text-label-sm font-medium ${pillCls}`}>{t(pillKey)}</span>
                            </td>
                          </tr>
                        )
                      })}
                    </tbody>
                  </table>
                </div>
              ))}
            </div>
          )}

        </div>
      </div>

      {/* Add Adjustment Modal */}
      <Modal
        open={adjModalOpen}
        onClose={() => setAdjModalOpen(false)}
        title={t('employees.adjustments.add')}
        footer={
          <>
            <button className="btn-secondary" onClick={() => setAdjModalOpen(false)}>{t('common.cancel')}</button>
            <button
              className="btn-primary"
              disabled={!adjNameAr || !adjNameEn || !adjAmount || addAdjMutation.isPending}
              onClick={() => addAdjMutation.mutate()}
            >
              {addAdjMutation.isPending
                ? <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
                : <span className="material-symbols-outlined text-base">save</span>}
              {t('common.save')}
            </button>
          </>
        }
      >
        <div className="space-y-4">
          {/* Type toggle */}
          <div className="space-y-1">
            <label className="text-label-md text-on-surface">{t('employees.adjustments.type')}</label>
            <div className="flex gap-2">
              <button
                type="button"
                onClick={() => setAdjType('Bonus')}
                className={`flex-1 py-2 rounded-lg border text-sm font-medium transition-colors ${
                  adjType === 'Bonus'
                    ? 'bg-success/10 border-success text-success'
                    : 'border-outline-variant/30 text-on-surface-variant hover:bg-surface-container/50'
                }`}
              >
                <span className="material-symbols-outlined text-base align-middle me-1">emoji_events</span>
                {t('employees.adjustments.bonus')}
              </button>
              <button
                type="button"
                onClick={() => setAdjType('Deduction')}
                className={`flex-1 py-2 rounded-lg border text-sm font-medium transition-colors ${
                  adjType === 'Deduction'
                    ? 'bg-error/10 border-error text-error'
                    : 'border-outline-variant/30 text-on-surface-variant hover:bg-surface-container/50'
                }`}
              >
                <span className="material-symbols-outlined text-base align-middle me-1">remove_circle</span>
                {t('employees.adjustments.deduction')}
              </button>
            </div>
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div className="space-y-1">
              <label className="text-label-md text-on-surface">{t('employees.adjustments.nameAr')}</label>
              <input type="text" value={adjNameAr} onChange={e => setAdjNameAr(e.target.value)} className="input-field" dir="rtl" />
            </div>
            <div className="space-y-1">
              <label className="text-label-md text-on-surface">{t('employees.adjustments.nameEn')}</label>
              <input type="text" value={adjNameEn} onChange={e => setAdjNameEn(e.target.value)} className="input-field" dir="ltr" />
            </div>
          </div>

          <div className="space-y-1">
            <label className="text-label-md text-on-surface">{t('employees.adjustments.amount')}</label>
            <input type="number" step="0.001" min="0" value={adjAmount} onChange={e => setAdjAmount(e.target.value)} className="input-field numeric" />
          </div>

          {/* Recurring toggle */}
          <div className="flex items-center gap-3">
            <input
              type="checkbox"
              id="adjRecurring"
              checked={adjRecurring}
              onChange={e => setAdjRecurring(e.target.checked)}
              className="w-4 h-4 accent-primary-container"
            />
            <label htmlFor="adjRecurring" className="text-label-md text-on-surface cursor-pointer">
              {t('employees.adjustments.recurring')}
            </label>
          </div>

          {/* Month/Year selectors (only when not recurring) */}
          {!adjRecurring && (
            <div className="grid grid-cols-2 gap-3">
              <div className="space-y-1">
                <label className="text-label-md text-on-surface">{t('employees.adjustments.month')}</label>
                <select value={adjMonth} onChange={e => setAdjMonth(+e.target.value)} className="input-field">
                  {MONTHS.map(m => <option key={m} value={m}>{m}</option>)}
                </select>
              </div>
              <div className="space-y-1">
                <label className="text-label-md text-on-surface">{t('employees.adjustments.year')}</label>
                <input type="number" value={adjYear} onChange={e => setAdjYear(+e.target.value)} className="input-field numeric" min={2020} max={2099} />
              </div>
            </div>
          )}

          <div className="space-y-1">
            <label className="text-label-md text-on-surface">{t('common.notes')} <span className="text-xs text-on-surface-variant font-normal">({t('common.optional')})</span></label>
            <textarea value={adjNotes} onChange={e => setAdjNotes(e.target.value)} className="input-field" rows={2} />
          </div>

          {addAdjMutation.isError && (
            <p className="text-error text-body-sm">
              {(addAdjMutation.error as any)?.response?.data?.error ?? t('employees.modal.failedToSave')}
            </p>
          )}
        </div>
      </Modal>

      {/* Terminate Employee Modal */}
      <Modal
        open={terminateModalOpen}
        onClose={closeTerminateModal}
        title={t('employees.terminate.modalTitle')}
        footer={
          terminateResult ? (
            <button className="btn-primary" onClick={closeTerminateModal}>
              {t('employees.terminate.done')}
            </button>
          ) : (
            <>
              <button className="btn-secondary" onClick={closeTerminateModal}>{t('common.cancel')}</button>
              <button
                className="btn-danger"
                disabled={!terminationDate || terminateMutation.isPending}
                onClick={() => terminateMutation.mutate()}
              >
                {terminateMutation.isPending
                  ? <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
                  : <span className="material-symbols-outlined text-base">person_remove</span>}
                {terminateMutation.isPending ? t('employees.terminate.confirming') : t('employees.terminate.confirm')}
              </button>
            </>
          )
        }
      >
        {terminateResult ? (
          <div className="space-y-4">
            <div className="flex items-center gap-3 p-4 bg-success/5 rounded-xl border border-success/20">
              <span className="material-symbols-outlined text-success text-3xl">check_circle</span>
              <p className="font-semibold text-on-surface">{t('employees.terminate.successTitle')}</p>
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div className="p-4 rounded-xl bg-surface-container-low border border-outline-variant/30">
                <p className="text-label-sm text-on-surface-variant mb-1">{t('employees.terminate.eosGratuity')}</p>
                <p className="numeric text-h3 font-bold text-on-surface">{terminateResult.eosGratuity.toFixed(3)} {terminateResult.currency}</p>
              </div>
              <div className="p-4 rounded-xl bg-surface-container-low border border-outline-variant/30">
                <p className="text-label-sm text-on-surface-variant mb-1">{t('employees.terminate.leaveEncashment')}</p>
                <p className="numeric text-h3 font-bold text-on-surface">{terminateResult.leaveEncashment.toFixed(3)} {terminateResult.currency}</p>
              </div>
            </div>
            <div className="p-4 rounded-xl bg-primary-container/5 border border-primary-container/20">
              <p className="text-label-sm text-on-surface-variant mb-1">{t('employees.terminate.totalPayout')}</p>
              <p className="numeric text-h2 font-bold text-primary-container">{terminateResult.totalPayout.toFixed(3)} {terminateResult.currency}</p>
            </div>
          </div>
        ) : (
          <div className="space-y-4">
            <p className="text-body-sm text-error">{t('employees.terminate.modalSubtitle')}</p>
            <div className="space-y-1">
              <label className="text-label-md text-on-surface">{t('employees.terminate.terminationDate')}</label>
              <input
                type="date"
                value={terminationDate}
                onChange={e => setTerminationDate(e.target.value)}
                className="input-field"
              />
            </div>
            <div className="space-y-1">
              <label className="text-label-md text-on-surface">
                {t('employees.terminate.reason')}
                <span className="text-xs text-on-surface-variant ms-1 font-normal">({t('common.optional')})</span>
              </label>
              <textarea
                value={terminationReason}
                onChange={e => setTerminationReason(e.target.value)}
                placeholder={t('employees.terminate.reasonPlaceholder')}
                className="input-field"
                rows={3}
              />
            </div>
            <div className="flex items-start gap-3 p-3 rounded-lg bg-surface-container-low">
              <input
                type="checkbox"
                id="encashLeave"
                checked={encashLeave}
                onChange={e => setEncashLeave(e.target.checked)}
                className="w-4 h-4 mt-0.5 accent-primary-container"
              />
              <div>
                <label htmlFor="encashLeave" className="text-label-md text-on-surface cursor-pointer">
                  {t('employees.terminate.encashLeave')}
                </label>
                <p className="text-xs text-on-surface-variant mt-0.5">{t('employees.terminate.encashLeaveHint')}</p>
              </div>
            </div>
            {terminateMutation.isError && (
              <p className="text-error text-body-sm">
                {(terminateMutation.error as any)?.response?.data?.error ?? t('common.unexpectedError')}
              </p>
            )}
          </div>
        )}
      </Modal>

      {/* Add Salary Change Modal */}
      <Modal
        open={salaryModalOpen}
        onClose={() => setSalaryModalOpen(false)}
        title={t('employees.modal.addSalaryChange')}
        footer={
          <>
            <button className="btn-secondary" onClick={() => setSalaryModalOpen(false)}>{t('common.cancel')}</button>
            <button
              className="btn-primary"
              disabled={!newBasic || !newEffective || addSalaryMutation.isPending}
              onClick={() => addSalaryMutation.mutate()}
            >
              {addSalaryMutation.isPending
                ? <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
                : <span className="material-symbols-outlined text-base">save</span>}
              {t('common.save')}
            </button>
          </>
        }
      >
        <div className="space-y-4">
          {/* Explanation */}
          <div className="p-3 bg-surface-container-low rounded-lg text-body-sm text-on-surface-variant">
            {t('employees.modal.salaryExplanation')}
          </div>
          <div className="space-y-1">
            <label className="text-label-md text-on-surface">{t('employees.modal.newBasicSalary')}</label>
            <input
              type="number"
              step="0.001"
              value={newBasic}
              onChange={(e) => setNewBasic(e.target.value)}
              className="input-field numeric"
              placeholder={t('common.placeholder.exampleSalary')}
            />
          </div>
          <div className="space-y-1">
            <label className="text-label-md text-on-surface">
              {t('employees.modal.sscDeclaredSalary')}
              <span className="text-xs text-on-surface-variant ms-1 font-normal">{t('employees.modal.sscDeclaredOptional')}</span>
            </label>
            <input
              type="number"
              step="0.001"
              value={newSscDeclared}
              onChange={(e) => setNewSscDeclared(e.target.value)}
              className="input-field numeric"
              placeholder={t('employees.modal.sscBasePlaceholder')}
            />
            <p className="text-xs text-on-surface-variant mt-0.5">
              {t('employees.modal.sscDeclareNote')}
            </p>
          </div>
          <div className="space-y-1">
            <label className="text-label-md text-on-surface">{t('employees.modal.effectiveFrom')}</label>
            <input
              type="date"
              value={newEffective}
              onChange={(e) => setNewEffective(e.target.value)}
              className="input-field"
            />
          </div>
          {addSalaryMutation.isError && (
            <p className="text-error text-body-sm">
              {(addSalaryMutation.error as any)?.response?.data?.message ?? t('employees.modal.failedToSave')}
            </p>
          )}
        </div>
      </Modal>
    </div>
  )
}
