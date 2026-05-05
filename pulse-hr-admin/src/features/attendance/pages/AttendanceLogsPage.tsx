import { Fragment, useEffect, useMemo, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { PieChart, Pie, Cell, ResponsiveContainer } from 'recharts'
import { format } from 'date-fns'
import { ar, enUS } from 'date-fns/locale'
import { PageHeader } from '../../../components/ui/PageHeader'
import { Avatar } from '../../../components/ui/Avatar'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { Modal } from '../../../components/ui/Modal'
import { attendanceService, type AttendanceRecord, type AttendanceCredit } from '../../../services/attendance'
import { employeeService, type ApiEmployee } from '../../../services/employees'
import { leavesService } from '../../../services/leaves'
import { useUiStore } from '../../../store/uiStore'

type Tab = 'all' | 'late' | 'onLeave'
type Granularity = 'daily' | 'monthly'

const DAILY_GRACE_MIN = 5
const MIN_LATE_DAYS_RULE4 = 7   // >6 → 7+
const MINUTES_PER_DAY = 480

function workingDaysInMonth(date: string, bitmask = 31): number {
  const d = new Date(date)
  const last = new Date(d.getFullYear(), d.getMonth() + 1, 0).getDate()
  let n = 0
  for (let i = 1; i <= last; i++) {
    const dow = new Date(d.getFullYear(), d.getMonth(), i).getDay()
    if (bitmask & (1 << dow)) n++
  }
  return n
}

function computeRule4Min(recs: AttendanceRecord[]): number {
  // Sort late days chronologically, then sum (m-5) for days 7+ only.
  const lateDays = recs
    .filter(r => computeMissing(r) > DAILY_GRACE_MIN)
    .sort((a, b) => a.date.localeCompare(b.date))
    .map(r => computeMissing(r))
  if (lateDays.length < MIN_LATE_DAYS_RULE4) return 0
  return lateDays.slice(MIN_LATE_DAYS_RULE4 - 1).reduce((s, m) => s + (m - DAILY_GRACE_MIN), 0)
}
const TODAY = new Date().toISOString().slice(0, 10)

function daysToHoursStr(days: number): string {
  const totalMin = Math.round(days * MINUTES_PER_DAY)
  const h = Math.floor(totalMin / 60)
  const m = totalMin % 60
  return m === 0 ? `${h}h` : `${h}h ${m}m`
}

function periodBounds(date: string, gran: Granularity): { from: string; to: string } {
  if (gran === 'daily') return { from: date, to: date }
  const [y, m] = date.split('-').map(Number)
  const lastDay = new Date(Date.UTC(y, m, 0)).getUTCDate()
  const pad = (n: number) => String(n).padStart(2, '0')
  return { from: `${y}-${pad(m)}-01`, to: `${y}-${pad(m)}-${pad(lastDay)}` }
}

function previousMonthBounds(date: string): { from: string; to: string } {
  const [y, m] = date.split('-').map(Number)
  const py = m === 1 ? y - 1 : y
  const pm = m === 1 ? 12 : m - 1
  const lastDay = new Date(Date.UTC(py, pm, 0)).getUTCDate()
  const pad = (n: number) => String(n).padStart(2, '0')
  return { from: `${py}-${pad(pm)}-01`, to: `${py}-${pad(pm)}-${pad(lastDay)}` }
}

function computeMissing(r: AttendanceRecord) {
  return Math.max(0, r.lateMinutes ?? 0)
       + Math.max(0, -(r.checkOutLateMinutes ?? 0))
       // Mid-day gaps between segments — covered by AttendanceCredits when an
       // approved مغادرة exists, charged as missing minutes when it doesn't.
       + Math.max(0, r.gapMinutes ?? 0)
}
function computeExtra(r: AttendanceRecord) {
  return Math.max(0, -(r.lateMinutes ?? 0)) + Math.max(0, r.checkOutLateMinutes ?? 0)
}

/** Sum of inter-segment gaps for a day. Trailing open segments contribute nothing. */
function gapMinutesForDay(sortedSegs: AttendanceRecord[]): number {
  if (sortedSegs.length <= 1) return 0
  let total = 0
  for (let i = 1; i < sortedSegs.length; i++) {
    const prevOut = sortedSegs[i - 1].checkOutAt
    const currIn = sortedSegs[i].checkInAt
    if (!prevOut || !currIn) continue
    const mins = Math.floor((new Date(currIn).getTime() - new Date(prevOut).getTime()) / 60000)
    if (mins > 0) total += mins
  }
  return total
}

/**
 * Multi-segment: collapse N rows per (employee, date) into one synthetic row whose
 * lateMinutes comes from the FIRST check-in, checkOutLateMinutes from the LAST
 * closed check-out, and gapMinutes from the sum of inter-segment intervals. A
 * 1-segment day collapses to itself with gap=0.
 */
function collapseByDate(rows: AttendanceRecord[]): AttendanceRecord[] {
  const byDate = new Map<string, AttendanceRecord[]>()
  for (const r of rows) {
    if (!byDate.has(r.date)) byDate.set(r.date, [])
    byDate.get(r.date)!.push(r)
  }
  return Array.from(byDate.entries()).map(([date, segs]) => {
    const sorted = [...segs].sort((a, b) =>
      (a.checkInAt ?? '').localeCompare(b.checkInAt ?? ''))
    const firstWithIn = sorted.find(r => r.checkInAt) ?? sorted[0]
    // Use the LATEST segment by checkInAt — if it's open, the employee is currently
    // at work and no early-checkout penalty should apply yet.
    const lastSeg = sorted[sorted.length - 1]
    const isCurrentlyOpen = !lastSeg.checkOutAt
    return {
      ...firstWithIn,
      date,
      checkInAt: firstWithIn.checkInAt,
      checkOutAt: isCurrentlyOpen ? undefined : lastSeg.checkOutAt,
      lateMinutes: firstWithIn.lateMinutes ?? null,
      checkOutLateMinutes: isCurrentlyOpen ? null : (lastSeg.checkOutLateMinutes ?? null),
      gapMinutes: gapMinutesForDay(sorted),
    }
  })
}

interface EmpRow {
  employee: ApiEmployee
  recs: AttendanceRecord[]            // collapsed (one row per date) — used by table cells
  rawRecs: AttendanceRecord[]         // un-collapsed segments — used by the Details panel
  credits: AttendanceCredit[]         // this employee's credits in the period — used by the panel
  missing: number
  extra: number
  net: number
  presentDays: number
  maxLate: number
  isOnLeave: boolean
  isAbsent: boolean
  isLate: boolean
  prevMissing: number
  lateDaysCount: number
  monthlyLimit: number
  excessOverCap: number
  rule4Min: number
  monthlyKind: 'present' | 'withinGrace' | 'late' | 'exceeded' | 'lateAndExceeded'
  isMonthlyLate: boolean       // any of {late, exceeded, lateAndExceeded} (for tab filtering)
  deductableMin: number        // > 0 when rule 3 tripped (exceeded or lateAndExceeded)
  dayMissing: number           // single-day effective missing (used in daily view)
  prevStatus: 'present' | 'withinGrace' | 'late' | 'exceeded' | 'lateAndExceeded' | 'noData'
}

export function AttendanceLogsPage() {
  const { t, i18n } = useTranslation()
  const isAr = i18n.language?.startsWith('ar')
  const [tab, setTab] = useState<Tab>('all')
  const [granularity, setGranularity] = useState<Granularity>('daily')
  const [date, setDate] = useState(TODAY)
  const [departmentId, setDepartmentId] = useState<string>('all')
  // Which employee row's Details panel is currently expanded (only one at a time
  // to keep the table readable). Reset whenever the period changes so the panel
  // doesn't show stale data after switching dates.
  const [expandedId, setExpandedId] = useState<string | null>(null)
  useEffect(() => { setExpandedId(null) }, [date, granularity, departmentId, tab])

  const [adjModal, setAdjModal] = useState<{
    employeeId: string; employeeName: string; period: string; net: number; kind: 'raise' | 'deduction'
  } | null>(null)
  const [adjAmount, setAdjAmount] = useState('')
  const [adjNotes, setAdjNotes] = useState('')
  const [deductMode, setDeductMode] = useState<'salary' | 'leave'>('salary')
  const [flash, setFlash] = useState<string | null>(null)

  const { from, to } = periodBounds(date, granularity)
  const prev = previousMonthBounds(date)
  const monthBounds = periodBounds(date, 'monthly')

  const { data: attendanceData, isLoading: attLoading } = useQuery({
    queryKey: ['attendance-page', from, to],
    queryFn: () => attendanceService.list({ from, to, page: 1, pageSize: 2000 }),
    placeholderData: (p) => p,
  })

  const { data: prevAttendance } = useQuery({
    queryKey: ['attendance-prev', prev.from, prev.to],
    queryFn: () => attendanceService.list({ from: prev.from, to: prev.to, page: 1, pageSize: 2000 }),
    placeholderData: (p) => p,
  })

  const { data: monthAttendance } = useQuery({
    queryKey: ['attendance-month', monthBounds.from, monthBounds.to],
    queryFn: () => attendanceService.list({ from: monthBounds.from, to: monthBounds.to, page: 1, pageSize: 2000 }),
    placeholderData: (p) => p,
  })

  const { data: employeesData, isLoading: empLoading } = useQuery({
    queryKey: ['employees-active'],
    queryFn: () => employeeService.list({ pageSize: 200, status: 'Active' }),
  })

  const { data: departments } = useQuery({
    queryKey: ['departments'],
    queryFn: () => employeeService.getDepartments(),
  })

  const { data: leavesData } = useQuery({
    queryKey: ['leaves-approved'],
    queryFn: () => leavesService.listRequests({ status: 'Approved', pageSize: 500 }),
  })

  const { data: creditsData } = useQuery({
    queryKey: ['attendance-credits', prev.from, monthBounds.to],
    queryFn: () => attendanceService.getCredits({ from: prev.from, to: monthBounds.to }),
  })

  const qc = useQueryClient()

  const salaryMutation = useMutation({
    mutationFn: (vars: { employeeId: string; kind: 'raise' | 'deduction'; amount: number; notes: string; month: number; year: number; attendanceDate?: string; attendanceMinutes?: number }) =>
      employeeService.addAdjustment(vars.employeeId, {
        type: vars.kind === 'raise' ? 'Bonus' : 'Deduction',
        nameAr: vars.kind === 'raise' ? 'علاوة حضور' : 'خصم حضور',
        nameEn: vars.kind === 'raise' ? 'Attendance Bonus' : 'Attendance Deduction',
        amount: vars.amount,
        applicableMonth: vars.month,
        applicableYear: vars.year,
        isRecurring: false,
        notes: vars.notes || undefined,
        attendanceDate: vars.attendanceDate,
        attendanceMinutes: vars.attendanceMinutes,
      }),
    onSuccess: (_, vars) => {
      setAdjModal(null); setAdjAmount(''); setAdjNotes('')
      setFlash(vars.kind === 'raise' ? t('attendance.adj.raiseSaved') : t('attendance.adj.deductionSaved'))
      setTimeout(() => setFlash(null), 2500)
      if (vars.attendanceDate) qc.invalidateQueries({ queryKey: ['attendance-credits'] })
    },
  })

  const leaveDeductMutation = useMutation({
    mutationFn: (vars: { employeeId: string; days: number; year: number; reason: string; attendanceDate?: string; attendanceMinutes?: number }) =>
      leavesService.deductBalance(vars.employeeId, {
        days: vars.days, year: vars.year, leaveTypeCode: 'ANNUAL', reason: vars.reason || undefined,
        attendanceDate: vars.attendanceDate, attendanceMinutes: vars.attendanceMinutes,
      }),
    onSuccess: (_, vars) => {
      setAdjModal(null); setAdjAmount(''); setAdjNotes('')
      setFlash(t('attendance.adj.leaveDeducted'))
      setTimeout(() => setFlash(null), 2500)
      if (vars.attendanceDate) qc.invalidateQueries({ queryKey: ['attendance-credits'] })
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { error?: string; remaining?: number } } }
      const reason = e?.response?.data?.error
      if (reason === 'InsufficientBalance') {
        const remDays = e.response?.data?.remaining ?? 0
        setFlash(t('attendance.adj.leaveInsufficient', { remaining: daysToHoursStr(Number(remDays)) }))
        setTimeout(() => setFlash(null), 3500)
      }
    },
  })

  const adjPending = salaryMutation.isPending || leaveDeductMutation.isPending

  const annualBalanceQuery = useQuery({
    queryKey: ['annual-balance', adjModal?.employeeId, adjModal?.period],
    queryFn: () => leavesService.getBalance(adjModal!.employeeId, Number(adjModal!.period.slice(0, 4))),
    enabled: !!(adjModal && adjModal.kind === 'deduction'),
  })
  const annualBalance = annualBalanceQuery.data?.find(b => b.leaveType.code === 'ANNUAL')

  const rows: EmpRow[] = useMemo(() => {
    if (!employeesData) return []
    // Keep the raw, un-collapsed segments for the Details panel; build a parallel
    // map of collapsed rows for the table cells.
    const rawByEmp = new Map<string, AttendanceRecord[]>()
    for (const r of (attendanceData?.items ?? [])) {
      if (!rawByEmp.has(r.employeeId)) rawByEmp.set(r.employeeId, [])
      rawByEmp.get(r.employeeId)!.push(r)
    }
    const recsByEmp = new Map<string, AttendanceRecord[]>()
    for (const [empId, segs] of rawByEmp) {
      recsByEmp.set(empId, collapseByDate(segs))
    }
    const prevRecsByEmp = new Map<string, AttendanceRecord[]>()
    for (const r of (prevAttendance?.items ?? [])) {
      if (!prevRecsByEmp.has(r.employeeId)) prevRecsByEmp.set(r.employeeId, [])
      prevRecsByEmp.get(r.employeeId)!.push(r)
    }
    for (const [empId, segs] of prevRecsByEmp) {
      prevRecsByEmp.set(empId, collapseByDate(segs))
    }
    // In daily mode: "on leave" means the employee has an approved leave covering the selected date.
    // In monthly mode: skip — a single leave day shouldn't shadow the whole month's status.
    const onLeaveSet = new Set<string>()
    if (granularity === 'daily') {
      for (const l of (leavesData?.items ?? [])) {
        if (l.endDate >= date && l.startDate <= date) onLeaveSet.add(l.employeeId)
      }
    }
    const workDaysByDept = new Map<string, number>()
    for (const d of (departments ?? [])) {
      workDaysByDept.set(d.id, d.workDays ?? 31)
    }
    // Aggregate attendance credits per (employeeId, date) across prev + current period.
    const creditByEmpDay = new Map<string, Map<string, number>>()
    for (const c of (creditsData ?? [])) {
      if (c.date < prev.from || c.date > to) continue
      let m = creditByEmpDay.get(c.employeeId)
      if (!m) { m = new Map(); creditByEmpDay.set(c.employeeId, m) }
      m.set(c.date, (m.get(c.date) ?? 0) + c.minutes)
    }
    // Per-record effective missing (after subtracting same-day credits).
    const effectiveMissing = (r: AttendanceRecord, empCredits: Map<string, number> | undefined) => {
      const raw = computeMissing(r)
      if (!empCredits) return raw
      const credit = empCredits.get(r.date) ?? 0
      return Math.max(0, raw - credit)
    }
    return employeesData.items
      .filter(e => departmentId === 'all' || e.department?.id === departmentId)
      .map<EmpRow>(e => {
        const recs = recsByEmp.get(e.id) ?? []
        const rawRecs = rawByEmp.get(e.id) ?? []
        const empCredits = creditByEmpDay.get(e.id)
        // Flatten the date→minutes map back to AttendanceCredit-shaped rows for the panel.
        const credits = (creditsData ?? []).filter(
          c => c.employeeId === e.id && c.date >= from && c.date <= to,
        )
        const missing = recs.reduce((s, r) => s + effectiveMissing(r, empCredits), 0)
        const extra = recs.reduce((s, r) => s + computeExtra(r), 0)
        const presentDays = recs.filter(r => r.checkInAt).length
        const maxLate = recs.reduce((m, r) => Math.max(m, r.lateMinutes ?? 0), 0)
        const lateDaysCount = recs.filter(r => effectiveMissing(r, empCredits) > DAILY_GRACE_MIN).length
        const isOnLeave = onLeaveSet.has(e.id)
        const isAbsent = !isOnLeave && presentDays === 0

        const bits = workDaysByDept.get(e.department?.id ?? '') ?? 31
        const monthlyLimit = DAILY_GRACE_MIN * workingDaysInMonth(date, bits)
        const excessOverCap = Math.max(0, missing - monthlyLimit)
        // Rule 4 also uses effective missing
        const rule4Recs = recs.filter(r => effectiveMissing(r, empCredits) > DAILY_GRACE_MIN)
        const rule4Min = (() => {
          if (rule4Recs.length < MIN_LATE_DAYS_RULE4) return 0
          const sorted = rule4Recs.sort((a, b) => a.date.localeCompare(b.date))
          return sorted.slice(MIN_LATE_DAYS_RULE4 - 1).reduce((s, r) => s + (effectiveMissing(r, empCredits) - DAILY_GRACE_MIN), 0)
        })()
        const lateDaysOver = lateDaysCount > MIN_LATE_DAYS_RULE4 - 1   // > 6
        const excessOver = excessOverCap > 0
        const monthlyKind: EmpRow['monthlyKind'] =
          lateDaysOver && excessOver ? 'lateAndExceeded'
          : excessOver ? 'exceeded'
          : lateDaysOver ? 'late'
          : missing > 0 ? 'withinGrace'
          : 'present'
        const isMonthlyLate = monthlyKind === 'late' || monthlyKind === 'exceeded' || monthlyKind === 'lateAndExceeded'
        // Deduction available only when rule 3 (cap exceeded) is tripped
        const deductableMin = excessOver ? excessOverCap : 0

        // Daily-mode `isLate`: any single-day effective missing > grace
        const isLate = recs.some(r => effectiveMissing(r, empCredits) > DAILY_GRACE_MIN)
        // Day-missing: in daily mode, recs has at most one record for the selected date
        const dayMissing = recs.length > 0 ? Math.max(0, ...recs.map(r => effectiveMissing(r, empCredits))) : 0

        // Previous month: same status logic, using prev recs + credits
        const prevRecs = prevRecsByEmp.get(e.id) ?? []
        const prevMissing = prevRecs.reduce((s, r) => s + effectiveMissing(r, empCredits), 0)
        const prevLateDays = prevRecs.filter(r => effectiveMissing(r, empCredits) > DAILY_GRACE_MIN).length
        const prevMonthlyLimit = DAILY_GRACE_MIN * workingDaysInMonth(prev.from, bits)
        const prevStatus: EmpRow['prevStatus'] = (() => {
          if (prevRecs.length === 0) return 'noData'
          const prevExcess = prevMissing > prevMonthlyLimit
          const prevManyDays = prevLateDays > MIN_LATE_DAYS_RULE4 - 1
          if (prevExcess && prevManyDays) return 'lateAndExceeded'
          if (prevExcess) return 'exceeded'
          if (prevManyDays) return 'late'
          if (prevMissing > 0) return 'withinGrace'
          return 'present'
        })()

        return {
          employee: e, recs, rawRecs, credits, missing, extra, net: extra - missing,
          presentDays, maxLate, isOnLeave, isAbsent, isLate,
          prevMissing,
          lateDaysCount,
          monthlyLimit, excessOverCap, rule4Min, monthlyKind, isMonthlyLate, deductableMin,
          dayMissing,
          prevStatus,
        }
      })
  }, [employeesData, attendanceData, prevAttendance, leavesData, departments, creditsData, departmentId, from, to, date, granularity, prev.from])

  const isLateForView = (r: EmpRow) => granularity === 'monthly' ? r.isMonthlyLate : r.isLate

  const visibleRows = useMemo(() => {
    if (tab === 'late') return rows.filter(isLateForView)
    if (tab === 'onLeave') return rows.filter(r => r.isOnLeave)
    return rows
  }, [rows, tab, granularity])

  const kpis = useMemo(() => {
    const totalMissing = rows.reduce((s, r) => s + r.missing, 0)
    const totalEmployees = rows.length
    const presentCount = rows.filter(r => r.presentDays > 0).length
    const lateCount = rows.filter(isLateForView).length
    const absentCount = rows.filter(r => r.isAbsent).length
    const onLeaveCount = rows.filter(r => r.isOnLeave).length
    return { totalMissing, totalEmployees, presentCount, lateCount, absentCount, onLeaveCount }
  }, [rows, granularity])

  const insights = useMemo(() => {
    const items = monthAttendance?.items ?? []
    let bucket0to5 = 0, bucket6to15 = 0, bucketOver15 = 0
    const lateCountByEmp = new Map<string, number>()
    for (const r of items) {
      const m = computeMissing(r)
      if (m === 0) bucket0to5++
      else if (m <= 5) bucket0to5++
      else if (m <= 15) bucket6to15++
      else bucketOver15++
      if (m > DAILY_GRACE_MIN) {
        lateCountByEmp.set(r.employeeId, (lateCountByEmp.get(r.employeeId) ?? 0) + 1)
      }
    }
    const totalDays = items.length
    const onTimeDays = bucket0to5
    const adherence = totalDays > 0 ? Math.round((onTimeDays / totalDays) * 100) : 100

    const empById = new Map<string, ApiEmployee>()
    for (const e of (employeesData?.items ?? [])) empById.set(e.id, e)
    const topLate = [...lateCountByEmp.entries()]
      .map(([eid, count]) => ({ employee: empById.get(eid), count }))
      .filter(x => x.employee != null)
      .sort((a, b) => b.count - a.count)
      .slice(0, 5)

    return {
      adherence,
      bucket0to5, bucket6to15, bucketOver15, totalDays,
      topLate,
    }
  }, [monthAttendance, employeesData])

  const tabs: { id: Tab; label: string; count: number }[] = [
    { id: 'all', label: t('attendance.tabs2.all'), count: kpis.totalEmployees },
    { id: 'late', label: t('attendance.tabs2.late'), count: kpis.lateCount },
    { id: 'onLeave', label: t('attendance.tabs2.onLeave'), count: kpis.onLeaveCount },
  ]

  const dateInputValue = granularity === 'monthly' ? date.slice(0, 7) : date
  const dateInputType = granularity === 'monthly' ? 'month' : 'date'
  const onDateChange = (v: string) => {
    if (granularity === 'monthly') setDate(`${v}-01`)
    else setDate(v)
  }
  const language = useUiStore(s => s.language)
  const dateLocale = language === 'ar' ? ar : enUS
  const dateDisplayText = (() => {
    const d = new Date(date)
    if (Number.isNaN(d.getTime())) return ''
    return granularity === 'monthly'
      ? format(d, 'LLLL yyyy', { locale: dateLocale })
      : format(d, 'dd / MM / yyyy', { locale: dateLocale })
  })()

  const isLoading = attLoading || empLoading

  const openAdjModal = (row: EmpRow, kind: 'raise' | 'deduction') => {
    const period = granularity === 'monthly' ? date.slice(0, 7) : date
    setAdjModal({
      employeeId: row.employee.id,
      employeeName: row.employee.displayName,
      period,
      net: row.net,
      kind,
    })
    setAdjAmount('')
    setAdjNotes('')
    setDeductMode('salary')
  }

  const openMonthlyDeductModal = (row: EmpRow) => {
    const period = date.slice(0, 7)
    setAdjModal({
      employeeId: row.employee.id,
      employeeName: row.employee.displayName,
      period,
      net: -row.deductableMin,
      kind: 'deduction',
    })
    setAdjAmount('')
    setAdjNotes('')
    setDeductMode('leave')
  }

  return (
    <div className="space-y-6">
      <PageHeader title={t('attendance.headerShort')} />

      {/* KPI strip — 4 cards */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard
          icon="schedule"
          color="error"
          label={t('attendance.kpi.totalMissing')}
          value={String(kpis.totalMissing)}
          suffix={t('attendance.adj.minutes')}
          sub={granularity === 'monthly'
            ? t('attendance.kpi.totalMissingSubMonthly', { limit: rows[0]?.monthlyLimit ?? 0 })
            : t('attendance.kpi.totalMissingSub', { limit: DAILY_GRACE_MIN })}
        />
        <KpiCard
          icon="how_to_reg"
          color="primary"
          label={t('attendance.kpi.daysPresent')}
          value={`${kpis.presentCount}/${kpis.totalEmployees}`}
          sub={t('attendance.kpi.daysPresentSub')}
        />
        <KpiCard
          icon="alarm"
          color="warning"
          label={t('attendance.kpi.late')}
          value={String(kpis.lateCount)}
          badge={kpis.lateCount > 0 ? `+${kpis.lateCount}` : undefined}
          sub={granularity === 'monthly'
            ? t('attendance.kpi.lateSubMonthly', { limit: rows[0]?.monthlyLimit ?? 0, minDays: MIN_LATE_DAYS_RULE4 })
            : t('attendance.kpi.lateSub', { limit: DAILY_GRACE_MIN })}
        />
        <KpiCard
          icon="person_off"
          color="error"
          label={t('attendance.kpi.absent')}
          value={String(kpis.absentCount)}
          badge={kpis.absentCount > 0 ? `+${kpis.absentCount}` : undefined}
          sub={t('attendance.kpi.absentSub')}
        />
      </div>

      {/* Filter bar */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-4 flex flex-wrap gap-4 items-end">
        <div>
          <label className="block text-label-md text-on-surface-variant mb-1">{t('attendance.filter.period')}</label>
          <div className="inline-flex rounded-full bg-surface-container-low p-1 gap-1">
            {(['daily', 'monthly'] as Granularity[]).map((g) => (
              <button
                key={g}
                onClick={() => setGranularity(g)}
                className={`px-5 py-1.5 rounded-full text-label-md font-medium transition-colors ${
                  granularity === g
                    ? 'bg-white text-on-surface shadow-sm'
                    : 'text-on-surface-variant hover:text-on-surface'
                }`}
              >
                {t(`attendance.granularity.${g}`)}
              </button>
            ))}
          </div>
        </div>
        {granularity === 'daily' ? (
          <div>
            <label className="block text-label-md text-on-surface-variant mb-1.5">{t('attendance.filter.date')}</label>
            <DateButton
              type="date"
              value={date}
              onChange={onDateChange}
              displayText={dateDisplayText}
              ariaLabel={t('attendance.filter.date')}
            />
          </div>
        ) : (
          <>
            <div>
              <label className="block text-label-md text-on-surface-variant mb-1.5">{t('attendance.filter.month')}</label>
              <StyledSelect
                value={String(new Date(date).getMonth())}
                onChange={(v) => {
                  const d = new Date(date)
                  d.setMonth(Number(v))
                  setDate(d.toISOString().slice(0, 10))
                }}
                options={Array.from({ length: 12 }, (_, i) => ({
                  value: String(i),
                  label: format(new Date(2000, i, 1), 'LLLL', { locale: dateLocale }),
                }))}
                icon="calendar_month"
              />
            </div>
            <div>
              <label className="block text-label-md text-on-surface-variant mb-1.5">{t('attendance.filter.year')}</label>
              <StyledSelect
                value={String(new Date(date).getFullYear())}
                onChange={(v) => {
                  const d = new Date(date)
                  d.setFullYear(Number(v))
                  setDate(d.toISOString().slice(0, 10))
                }}
                options={(() => {
                  const cur = new Date().getFullYear()
                  return Array.from({ length: 7 }, (_, i) => {
                    const y = cur - 3 + i
                    return { value: String(y), label: String(y) }
                  })
                })()}
                icon="event"
              />
            </div>
          </>
        )}
        <div>
          <label className="block text-label-md text-on-surface-variant mb-1.5">{t('attendance.filter.department')}</label>
          <div className="relative">
            <span className="material-symbols-outlined text-base text-on-surface-variant absolute top-1/2 -translate-y-1/2 start-3 pointer-events-none">apartment</span>
            <select
              value={departmentId}
              onChange={(e) => setDepartmentId(e.target.value)}
              className="bg-surface-container-low border border-outline-variant/40 rounded-lg ps-9 pe-9 py-2 text-body-sm text-on-surface min-w-48 appearance-none cursor-pointer focus:outline-none focus:ring-2 focus:ring-primary/30 hover:bg-surface-container"
            >
              <option value="all">{t('attendance.filter.allDepts')}</option>
              {departments?.map(d => (
                <option key={d.id} value={d.id}>{isAr ? (d.nameAr || d.name) : (d.nameEn || d.name)}</option>
              ))}
            </select>
            <span className="material-symbols-outlined text-base text-on-surface-variant absolute top-1/2 -translate-y-1/2 end-3 pointer-events-none">expand_more</span>
          </div>
        </div>
      </div>

      {/* Tabs */}
      <div className="flex gap-1 border-b border-outline-variant/30">
        {tabs.map((tb) => (
          <button
            key={tb.id}
            onClick={() => setTab(tb.id)}
            className={`px-4 py-2 text-label-md font-medium transition-colors border-b-2 -mb-px inline-flex items-center gap-2 ${
              tab === tb.id
                ? 'border-primary text-primary'
                : 'border-transparent text-on-surface-variant hover:text-on-surface'
            }`}
          >
            <span>{tb.label}</span>
            <span className={`px-2 py-0.5 rounded-full text-label-sm ${
              tab === tb.id ? 'bg-primary-container text-primary' : 'bg-surface-container text-on-surface-variant'
            }`}>{tb.count}</span>
          </button>
        ))}
      </div>

      {flash && (
        <div className="px-4 py-2 rounded-md bg-success/10 text-success text-label-md flex items-center gap-2">
          <span className="material-symbols-outlined text-base">check_circle</span>{flash}
        </div>
      )}

      {/* Status legend (monthly only) */}
      {granularity === 'monthly' && (
        <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-3 flex flex-col gap-2">
          <div className="flex flex-wrap items-center gap-2">
            <span className="text-label-md text-on-surface-variant me-1">{t('attendance.legend.title')}</span>
            {(['present', 'withinGrace', 'late', 'exceeded', 'lateAndExceeded'] as const).map((k) => (
              <span
                key={k}
                title={t(`attendance.pillDesc.${k}`)}
                className={`px-2.5 py-1 rounded-full text-label-sm cursor-help ${MONTHLY_KIND_COLOR[k]}`}
              >
                {t(KIND_KEY[k])}
              </span>
            ))}
          </div>
          <span className="text-label-sm text-on-surface-variant">{t('attendance.legend.limitNote')}</span>
        </div>
      )}

      {/* Table */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30">
        {isLoading ? (
          <div className="py-16 flex justify-center"><LoadingSpinner /></div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-body-sm">
              <thead>
                <tr className="bg-surface-container-low border-b border-outline-variant/30">
                  {[
                    '',                                     // chevron column for Details toggle
                    t('attendance.columns.employee'),
                    t('attendance.columns.department'),
                    ...(granularity === 'daily' ? [t('attendance.columns.checkIn'), t('attendance.columns.checkOut'), t('attendance.columns.gap')] : []),
                    t('attendance.columns.missingMin'),
                    ...(granularity === 'monthly' ? [t('attendance.columns.lateDays'), t('attendance.columns.prevMonth')] : []),
                    granularity === 'monthly' ? t('attendance.columns.monthStatus') : t('attendance.status'),
                    t('attendance.adj.actions'),
                  ].map((col, i) => (
                    <th key={`${i}-${col}`} className="text-center px-4 py-3 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider">
                      {col}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-outline-variant/20">
                {visibleRows.length === 0 ? (
                  <tr><td colSpan={granularity === 'daily' ? 9 : 8} className="py-12 text-center text-on-surface-variant">{t('attendance.noRecords')}</td></tr>
                ) : visibleRows.map((r) => {
                  const isExpanded = expandedId === r.employee.id
                  const colCount = granularity === 'daily' ? 9 : 8
                  return (
                  <Fragment key={r.employee.id}>
                  <tr className="hover:bg-surface-container/40 transition-colors">
                    <td className="px-2 py-4 text-center">
                      <button
                        onClick={() => setExpandedId(isExpanded ? null : r.employee.id)}
                        className="p-1.5 rounded-md text-on-surface-variant hover:bg-surface-container transition-colors"
                        aria-label={isExpanded ? t('attendance.details.collapse') : t('attendance.details.expand')}
                        title={isExpanded ? t('attendance.details.collapse') : t('attendance.details.expand')}
                      >
                        <span className="material-symbols-outlined text-xl">
                          {isExpanded ? 'keyboard_arrow_up' : 'keyboard_arrow_down'}
                        </span>
                      </button>
                    </td>
                    <td className="px-4 py-4">
                      <div className="flex items-center justify-center gap-3">
                        <Avatar name={r.employee.displayName} size="sm" />
                        <p className="font-medium text-on-surface">{r.employee.displayName}</p>
                      </div>
                    </td>
                    <td className="px-4 py-4 text-center text-on-surface-variant">{(isAr ? r.employee.department?.nameAr : r.employee.department?.nameEn) || r.employee.department?.name || '—'}</td>
                    {granularity === 'daily' && (() => {
                      const rec = r.recs[0]
                      const gap = rec?.gapMinutes ?? 0
                      const fmt = (iso?: string) => iso ? new Date(iso).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false }) : '—'
                      return (
                        <>
                          <td className="px-4 py-4 text-center numeric text-on-surface" dir="ltr">{fmt(rec?.checkInAt)}</td>
                          <td className="px-4 py-4 text-center numeric text-on-surface" dir="ltr">{fmt(rec?.checkOutAt)}</td>
                          <td
                            className={`px-4 py-4 text-center numeric ${gap > 0 ? 'text-warning font-medium' : 'text-on-surface-variant'}`}
                            title={gap > 0 ? t('attendance.gapTooltip') : undefined}
                          >
                            {gap > 0 ? `${gap} ${t('attendance.adj.minutes')}` : '—'}
                          </td>
                        </>
                      )
                    })()}
                    <td className={`px-4 py-4 text-center numeric font-semibold ${(() => {
                      const v = r.missing
                      if (granularity === 'daily') {
                        return v < DAILY_GRACE_MIN ? 'text-success' : v === DAILY_GRACE_MIN ? 'text-warning' : 'text-error'
                      }
                      if (v === 0) return 'text-success'
                      return v > r.monthlyLimit ? 'text-error' : 'text-warning'
                    })()}`}>
                      {r.missing} {t('attendance.adj.minutes')}
                    </td>
                    {granularity === 'monthly' && (
                      <td className={`px-4 py-4 text-center numeric font-semibold ${r.lateDaysCount > 0 ? 'text-warning' : 'text-on-surface-variant'}`}>
                        {r.lateDaysCount > 0 ? `${r.lateDaysCount} ${t('common.days')}` : '—'}
                      </td>
                    )}
                    {granularity === 'monthly' && (
                      <td className="px-4 py-4 text-center">
                        <PrevStatusPill kind={r.prevStatus} t={t} />
                      </td>
                    )}
                    <td className="px-4 py-4 text-center">
                      <StatusPill row={r} granularity={granularity} t={t} />
                    </td>
                    <td className="px-4 py-4 text-center">
                      <RowActionsMenu row={r} granularity={granularity} t={t} onAction={openAdjModal} onMonthlyDeduct={openMonthlyDeductModal} />
                    </td>
                  </tr>
                  {isExpanded && (
                    <tr className="bg-surface-container-low/40">
                      <td colSpan={colCount} className="px-6 py-4">
                        <DetailsPanel
                          row={r}
                          granularity={granularity}
                          date={date}
                          isAr={!!isAr}
                          t={t}
                        />
                      </td>
                    </tr>
                  )}
                  </Fragment>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* HR Insights section */}
      <div className="space-y-4">
        <div>
          <h2 className="text-h3 font-bold text-on-surface">{t('attendance.insights.title')}</h2>
          <p className="text-label-md text-on-surface-variant mt-1">{t('attendance.insights.subtitle')}</p>
        </div>
        <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
          <AdherenceCard percent={insights.adherence} label={t('attendance.insights.adherence')} />
          <DistributionCard
            title={t('attendance.insights.distribution')}
            buckets={[
              { label: t('attendance.insights.bucketLow'), value: insights.bucket0to5, color: 'bg-success' },
              { label: t('attendance.insights.bucketMid'), value: insights.bucket6to15, color: 'bg-warning' },
              { label: t('attendance.insights.bucketHigh'), value: insights.bucketOver15, color: 'bg-error' },
            ]}
            total={insights.totalDays}
          />
          <TopLateCard
            title={t('attendance.insights.topLate')}
            items={insights.topLate}
            unitLabel={t('attendance.insights.times')}
          />
        </div>
      </div>

      {/* Adjustment modal — preserved */}
      {adjModal && (
        <Modal
          open={true}
          onClose={() => setAdjModal(null)}
          title={adjModal.kind === 'raise' ? t('attendance.adj.raiseTitle') : t('attendance.adj.deductionTitle')}
          size="sm"
          footer={
            <>
              <button onClick={() => setAdjModal(null)} className="btn-ghost px-4 py-2">
                {t('common.cancel')}
              </button>
              <button
                disabled={(() => {
                  if (adjPending) return true
                  if (adjModal.kind === 'deduction' && deductMode === 'leave') {
                    const m = Math.abs(adjModal.net)
                    if (m <= 0) return true
                    if (annualBalance != null && Math.round(annualBalance.remainingDays * MINUTES_PER_DAY) < m) return true
                    return false
                  }
                  return !adjAmount || Number(adjAmount) <= 0
                })()}
                onClick={() => {
                  const period = adjModal.period
                  const year = Number(period.slice(0, 4))
                  const month = Number(period.length >= 7 ? period.slice(5, 7) : new Date().getMonth() + 1)
                  // Tag with attendance date+minutes only when this came from a daily-view row.
                  // Daily period is YYYY-MM-DD (length 10); monthly is YYYY-MM (length 7).
                  const isDailyOrigin = adjModal.period.length === 10
                  const attendanceDate = isDailyOrigin ? adjModal.period : undefined
                  const attendanceMinutes = (isDailyOrigin && adjModal.kind === 'deduction')
                    ? Math.abs(adjModal.net) : undefined
                  if (adjModal.kind === 'deduction' && deductMode === 'leave') {
                    leaveDeductMutation.mutate({
                      employeeId: adjModal.employeeId,
                      days: Math.abs(adjModal.net) / MINUTES_PER_DAY,
                      year,
                      reason: adjNotes,
                      attendanceDate,
                      attendanceMinutes,
                    })
                  } else {
                    salaryMutation.mutate({
                      employeeId: adjModal.employeeId,
                      kind: adjModal.kind,
                      amount: Number(adjAmount),
                      notes: adjNotes,
                      month,
                      year,
                      attendanceDate,
                      attendanceMinutes,
                    })
                  }
                }}
                className={`px-4 py-2 rounded-md font-medium text-white disabled:opacity-50 ${
                  adjModal.kind === 'raise' ? 'bg-success hover:bg-success/90' : 'bg-error hover:bg-error/90'
                }`}
              >
                {adjPending ? '…' : t('common.save')}
              </button>
            </>
          }
        >
          <div className="space-y-4">
            <div className="flex items-center gap-3 p-3 rounded-md bg-surface-container-low">
              <Avatar name={adjModal.employeeName} size="sm" />
              <div>
                <p className="font-medium text-on-surface">{adjModal.employeeName}</p>
                <p className="text-label-md text-on-surface-variant">
                  {adjModal.period} · {adjModal.net > 0 ? '+' : ''}{adjModal.net} {t('attendance.adj.minutes')}
                </p>
              </div>
            </div>

            {adjModal.kind === 'deduction' && (
              <div className="inline-flex rounded-lg border border-outline-variant/40 overflow-hidden w-full">
                {(['salary', 'leave'] as const).map((m) => (
                  <button
                    key={m}
                    type="button"
                    onClick={() => { setDeductMode(m); setAdjAmount('') }}
                    className={`flex-1 px-3 py-2 text-label-md transition-colors ${
                      deductMode === m ? 'bg-primary text-white' : 'bg-white text-on-surface hover:bg-surface-container'
                    }`}
                  >
                    {t(`attendance.adj.mode.${m}`)}
                  </button>
                ))}
              </div>
            )}

            {adjModal.kind === 'deduction' && deductMode === 'leave' && (() => {
              const deductMinutes = Math.abs(adjModal.net)
              const deductDays = deductMinutes / MINUTES_PER_DAY
              const remainingMin = annualBalance ? Math.round(annualBalance.remainingDays * MINUTES_PER_DAY) : 0
              const insufficient = annualBalance != null && remainingMin < deductMinutes
              return (
                <>
                  <div className="p-3 rounded-md bg-info-container/20 border border-info/30 text-label-md">
                    {annualBalanceQuery.isLoading ? (
                      <span className="text-on-surface-variant">{t('common.loading')}</span>
                    ) : annualBalance ? (
                      <div className="flex items-center justify-between">
                        <span className="text-on-surface-variant">{t('attendance.adj.annualRemaining')}</span>
                        <span className="numeric font-semibold text-on-surface">
                          {daysToHoursStr(annualBalance.remainingDays)} / {daysToHoursStr(annualBalance.entitledDays)}
                        </span>
                      </div>
                    ) : (
                      <span className="text-warning">{t('attendance.adj.noAnnualBalance')}</span>
                    )}
                  </div>
                  <div className="p-3 rounded-md bg-error/5 border border-error/20">
                    <div className="flex items-center justify-between text-label-md">
                      <span className="text-on-surface-variant">{t('attendance.adj.willDeduct')}</span>
                      <span className="numeric font-semibold text-error">
                        {deductMinutes} {t('attendance.adj.minutes')} ({daysToHoursStr(deductDays)})
                      </span>
                    </div>
                    {insufficient && (
                      <p className="mt-2 text-label-md text-error">
                        {t('attendance.adj.leaveInsufficient', { remaining: daysToHoursStr(annualBalance!.remainingDays) })}
                      </p>
                    )}
                  </div>
                </>
              )
            })()}

            {(adjModal.kind === 'raise' || deductMode === 'salary') && (
              <div>
                <label className="block text-label-md text-on-surface-variant mb-1">
                  {t('attendance.adj.amount')}
                </label>
                <input
                  type="number"
                  min="0"
                  step="0.001"
                  autoFocus
                  value={adjAmount}
                  onChange={(e) => setAdjAmount(e.target.value)}
                  className="input-field w-full"
                  placeholder="0.000"
                />
              </div>
            )}
            <div>
              <label className="block text-label-md text-on-surface-variant mb-1">
                {t('attendance.adj.notes')} <span className="text-on-surface-variant/60">({t('common.optional')})</span>
              </label>
              <textarea
                value={adjNotes}
                onChange={(e) => setAdjNotes(e.target.value)}
                rows={2}
                className="input-field w-full resize-none"
              />
            </div>
          </div>
        </Modal>
      )}
    </div>
  )
}

function KpiCard({
  icon, color, label, value, suffix, sub, badge,
}: {
  icon: string
  color: 'primary' | 'success' | 'warning' | 'error'
  label: string
  value: string
  suffix?: string
  sub?: string
  badge?: string
}) {
  const colorMap = {
    primary: { ring: 'bg-primary/10 text-primary' },
    success: { ring: 'bg-success/10 text-success' },
    warning: { ring: 'bg-warning/10 text-warning' },
    error: { ring: 'bg-error/10 text-error' },
  }[color]
  return (
    <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-5">
      <div className="flex items-start justify-between mb-2">
        <p className="text-label-md text-on-surface-variant">{label}</p>
        <div className="relative">
          <div className={`w-8 h-8 rounded-full flex items-center justify-center ${colorMap.ring}`}>
            <span className="material-symbols-outlined text-lg">{icon}</span>
          </div>
          {badge && (
            <span className="absolute -top-1 -end-1 px-1.5 py-0 rounded-full bg-error text-white text-[10px] font-semibold leading-4">{badge}</span>
          )}
        </div>
      </div>
      <div className="flex items-baseline gap-1.5">
        <p className="text-h1 font-bold text-on-surface numeric">{value}</p>
        {suffix && <span className="text-body-sm text-on-surface-variant">{suffix}</span>}
      </div>
      {sub && <p className="text-label-sm text-on-surface-variant mt-1">{sub}</p>}
    </div>
  )
}

function StyledSelect({ value, onChange, options, icon }: {
  value: string
  onChange: (v: string) => void
  options: { value: string; label: string }[]
  icon: string
}) {
  return (
    <div className="relative">
      <span className="material-symbols-outlined text-base text-on-surface-variant absolute top-1/2 -translate-y-1/2 start-3 pointer-events-none">{icon}</span>
      <select
        value={value}
        onChange={(e) => onChange(e.target.value)}
        className="bg-surface-container-low border border-outline-variant/40 rounded-lg ps-9 pe-9 py-2 text-body-sm text-on-surface min-w-32 appearance-none cursor-pointer focus:outline-none focus:ring-2 focus:ring-primary/30 hover:bg-surface-container"
      >
        {options.map(o => (
          <option key={o.value} value={o.value}>{o.label}</option>
        ))}
      </select>
      <span className="material-symbols-outlined text-base text-on-surface-variant absolute top-1/2 -translate-y-1/2 end-3 pointer-events-none">expand_more</span>
    </div>
  )
}

function DateButton({ type, value, onChange, displayText, ariaLabel }: {
  type: 'date' | 'month'
  value: string
  onChange: (v: string) => void
  displayText: string
  ariaLabel: string
}) {
  const inputRef = useRef<HTMLInputElement>(null)
  const openPicker = () => {
    const el = inputRef.current
    if (!el) return
    if (typeof el.showPicker === 'function') {
      try { el.showPicker(); return } catch { /* fall through */ }
    }
    el.focus()
    el.click()
  }
  return (
    <button
      type="button"
      onClick={openPicker}
      className="relative inline-flex items-center gap-2 bg-surface-container-low border border-outline-variant/40 rounded-lg px-3 py-2 text-body-sm text-on-surface min-w-44 cursor-pointer focus:outline-none focus:ring-2 focus:ring-primary/30 hover:bg-surface-container"
      aria-label={ariaLabel}
    >
      <span className="material-symbols-outlined text-base text-on-surface-variant">calendar_month</span>
      <span className="flex-1 numeric text-start" dir="ltr">{displayText}</span>
      <span className="material-symbols-outlined text-base text-on-surface-variant">expand_more</span>
      <input
        ref={inputRef}
        type={type}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        className="absolute opacity-0 pointer-events-none"
        style={{ left: 0, bottom: 0, width: 1, height: 1 }}
        tabIndex={-1}
      />
    </button>
  )
}

function RowActionsMenu({ row, granularity, t, onAction, onMonthlyDeduct }: {
  row: EmpRow
  granularity: Granularity
  t: (k: string, opts?: Record<string, unknown>) => string
  onAction: (row: EmpRow, kind: 'raise' | 'deduction') => void
  onMonthlyDeduct: (row: EmpRow) => void
}) {
  const [open, setOpen] = useState(false)
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (!open) return
    const handler = (e: MouseEvent) => {
      if (ref.current && !ref.current.contains(e.target as Node)) setOpen(false)
    }
    document.addEventListener('mousedown', handler)
    return () => document.removeEventListener('mousedown', handler)
  }, [open])

  const showMonthlyDeduct = granularity === 'monthly' && row.deductableMin > 0
  // In monthly view, hide the raise option when the employee is in violation
  const canRaise = row.net > 0 && !(granularity === 'monthly' && row.isMonthlyLate)
  const canDeduct = row.net < 0 && !showMonthlyDeduct  // monthly-deduct supersedes generic deduct
  const hasAny = canRaise || canDeduct || showMonthlyDeduct

  return (
    <div ref={ref} className="relative inline-block">
      <button
        onClick={() => setOpen(o => !o)}
        className="p-1.5 rounded-md text-on-surface-variant hover:bg-surface-container transition-colors"
        aria-label="actions"
      >
        <span className="material-symbols-outlined">more_horiz</span>
      </button>
      {open && hasAny && (
        <div className="absolute end-0 top-full mt-1 z-20 bg-white rounded-md shadow-level-2 border border-outline-variant/30 min-w-56 py-1">
          {showMonthlyDeduct && (
            <button
              onClick={() => { setOpen(false); onMonthlyDeduct(row) }}
              className="w-full text-start px-3 py-2 text-label-md hover:bg-surface-container flex items-center gap-2 text-error font-medium"
            >
              <span className="material-symbols-outlined text-base">timer_off</span>
              {t('attendance.adj.deductMonthly', { min: row.deductableMin })}
            </button>
          )}
          {canRaise && (
            <button
              onClick={() => { setOpen(false); onAction(row, 'raise') }}
              className="w-full text-start px-3 py-2 text-label-md hover:bg-surface-container flex items-center gap-2 text-success"
            >
              <span className="material-symbols-outlined text-base">trending_up</span>
              {t('attendance.adj.addRaise')}
            </button>
          )}
          {canDeduct && (
            <button
              onClick={() => { setOpen(false); onAction(row, 'deduction') }}
              className="w-full text-start px-3 py-2 text-label-md hover:bg-surface-container flex items-center gap-2 text-error"
            >
              <span className="material-symbols-outlined text-base">trending_down</span>
              {t('attendance.adj.addDeduction')}
            </button>
          )}
        </div>
      )}
    </div>
  )
}

function AdherenceCard({ percent, label }: { percent: number; label: string }) {
  const data = [{ name: 'on', value: percent }, { name: 'off', value: 100 - percent }]
  return (
    <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-5 flex flex-col">
      <p className="text-label-md text-on-surface mb-3">{label}</p>
      <div className="relative h-44 flex items-center justify-center">
        <ResponsiveContainer width="100%" height="100%">
          <PieChart>
            <Pie data={data} dataKey="value" innerRadius={55} outerRadius={75} startAngle={90} endAngle={-270} stroke="none">
              <Cell fill="#3B5BDB" />
              <Cell fill="#E5E7EB" />
            </Pie>
          </PieChart>
        </ResponsiveContainer>
        <div className="absolute inset-0 flex items-center justify-center pointer-events-none">
          <p className="text-h2 font-bold text-on-surface numeric">{percent}%</p>
        </div>
      </div>
    </div>
  )
}

function DistributionCard({ title, buckets, total }: {
  title: string
  buckets: { label: string; value: number; color: string }[]
  total: number
}) {
  return (
    <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-5">
      <p className="text-label-md text-on-surface mb-4">{title}</p>
      <div className="space-y-3">
        {buckets.map((b) => {
          const pct = total > 0 ? Math.round((b.value / total) * 100) : 0
          return (
            <div key={b.label}>
              <div className="flex items-center justify-between text-label-sm text-on-surface-variant mb-1">
                <span>{b.label}</span>
                <span className="numeric font-semibold text-on-surface">{b.value}</span>
              </div>
              <div className="h-2 bg-surface-container-low rounded-full overflow-hidden">
                <div className={`h-full ${b.color} rounded-full`} style={{ width: `${pct}%` }} />
              </div>
            </div>
          )
        })}
      </div>
    </div>
  )
}

function TopLateCard({ title, items, unitLabel }: {
  title: string
  items: { employee?: ApiEmployee; count: number }[]
  unitLabel: string
}) {
  return (
    <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-5">
      <p className="text-label-md text-on-surface mb-4">{title}</p>
      {items.length === 0 ? (
        <p className="text-label-md text-on-surface-variant py-8 text-center">—</p>
      ) : (
        <div className="space-y-3">
          {items.map((it) => (
            <div key={it.employee!.id} className="flex items-center gap-3">
              <Avatar name={it.employee!.displayName} size="sm" />
              <div className="flex-1 min-w-0">
                <p className="text-body-sm font-medium text-on-surface truncate">{it.employee!.displayName}</p>
                <p className="text-label-sm text-on-surface-variant truncate">{it.employee!.department?.name ?? ''}</p>
              </div>
              <span className="px-2 py-1 rounded-full bg-error/10 text-error text-label-sm font-semibold whitespace-nowrap">
                {it.count} {unitLabel}
              </span>
            </div>
          ))}
        </div>
      )}
    </div>
  )
}

// ────────────────────────────────────────────────────────────────────────────
// DetailsPanel — expandable breakdown shown under an employee row.
// ────────────────────────────────────────────────────────────────────────────

type TFn = (key: string, opts?: Record<string, unknown>) => string

/** Format an ISO timestamp as HH:mm in the browser's locale (24h, LTR). */
function fmtTime(iso?: string | null): string {
  if (!iso) return '—'
  return new Date(iso).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false })
}

/** Inter-segment gaps for a single sorted-by-checkInAt list. */
function computeGaps(sorted: AttendanceRecord[]): Array<{ minutes: number; afterIdx: number }> {
  const gaps: Array<{ minutes: number; afterIdx: number }> = []
  for (let i = 1; i < sorted.length; i++) {
    const prevOut = sorted[i - 1].checkOutAt
    const currIn = sorted[i].checkInAt
    if (!prevOut || !currIn) continue
    const mins = Math.floor((new Date(currIn).getTime() - new Date(prevOut).getTime()) / 60000)
    if (mins > 0) gaps.push({ minutes: mins, afterIdx: i - 1 })
  }
  return gaps
}

/**
 * Returns true if the gap (prevSeg.checkOutAt → currSeg.checkInAt) overlaps any
 * approved leave-credit window for the day. We don't have explicit leave time
 * ranges via the credit row alone, so we heuristically treat ANY same-day credit
 * as covering. The Math section uses precise totals; this is just for the inline
 * "covered / not covered" badge.
 */
function gapHasCoveringCredit(date: string, credits: AttendanceCredit[]): boolean {
  return credits.some(c => c.date === date && c.minutes > 0)
}

function DetailsPanel({
  row,
  granularity,
  date,
  isAr,
  t,
}: {
  row: EmpRow
  granularity: Granularity
  date: string
  isAr: boolean
  t: TFn
}) {
  // Group raw segments by date, sorted by checkInAt within each date.
  const segsByDate = useMemo(() => {
    const map = new Map<string, AttendanceRecord[]>()
    for (const r of row.rawRecs) {
      if (!map.has(r.date)) map.set(r.date, [])
      map.get(r.date)!.push(r)
    }
    for (const [d, segs] of map) {
      map.set(d, [...segs].sort((a, b) => (a.checkInAt ?? '').localeCompare(b.checkInAt ?? '')))
    }
    return map
  }, [row.rawRecs])

  // Daily mode: focus on the selected date only.
  // Monthly mode: walk every date with at least one segment OR credit, sorted asc.
  const dates = useMemo(() => {
    if (granularity === 'daily') return [date]
    const set = new Set<string>([
      ...segsByDate.keys(),
      ...row.credits.map(c => c.date),
    ])
    return [...set].sort()
  }, [granularity, date, segsByDate, row.credits])

  if (dates.length === 0 || (granularity === 'daily' && (segsByDate.get(date)?.length ?? 0) === 0)) {
    return (
      <div className="bg-white rounded-lg border border-outline-variant/30 p-5">
        <p className="text-body-sm text-on-surface-variant">{t('attendance.details.noSegments')}</p>
      </div>
    )
  }

  return (
    <div className="bg-white rounded-lg border border-outline-variant/30 p-5 space-y-4" dir={isAr ? 'rtl' : 'ltr'}>
      <div className="flex items-baseline justify-between">
        <h3 className="text-body-md font-semibold text-on-surface">
          {t('attendance.details.title', { name: row.employee.displayName })}
        </h3>
        <p className="text-label-sm text-on-surface-variant">{t('attendance.details.subtitle')}</p>
      </div>

      <div className="space-y-6">
        {dates.map(d => (
          <DayBreakdown
            key={d}
            date={d}
            segs={segsByDate.get(d) ?? []}
            credits={row.credits.filter(c => c.date === d)}
            isAr={isAr}
            t={t}
            standalone={granularity === 'daily'}
          />
        ))}
      </div>

      {granularity === 'monthly' && (
        <MonthlyTotals row={row} dates={dates} segsByDate={segsByDate} t={t} />
      )}
    </div>
  )
}

function DayBreakdown({
  date,
  segs,
  credits,
  isAr,
  t,
  standalone,
}: {
  date: string
  segs: AttendanceRecord[]
  credits: AttendanceCredit[]
  isAr: boolean
  t: TFn
  standalone: boolean   // true in daily mode → bigger heading; false in monthly
}) {
  const sorted = segs   // already sorted by caller
  const firstSeg = sorted[0]
  const lastSeg = sorted[sorted.length - 1]
  const isCurrentlyOpen = lastSeg && !lastSeg.checkOutAt

  const gaps = computeGaps(sorted)
  const lateMin = Math.max(0, firstSeg?.lateMinutes ?? 0)
  const earlyMin = isCurrentlyOpen ? 0 : Math.max(0, -(lastSeg?.checkOutLateMinutes ?? 0))
  const gapMin = gaps.reduce((s, g) => s + g.minutes, 0)
  const totalCredit = credits.reduce((s, c) => s + c.minutes, 0)
  const rawMissing = lateMin + earlyMin + gapMin
  const effective = Math.max(0, rawMissing - totalCredit)

  const dateLabel = new Date(date).toLocaleDateString(isAr ? 'ar' : 'en', {
    weekday: 'short', month: 'short', day: 'numeric',
  })

  return (
    <div className={standalone ? '' : 'border-t border-outline-variant/20 pt-4'}>
      <h4 className={standalone ? 'text-body-md font-semibold text-on-surface mb-3' : 'text-body-sm font-semibold text-on-surface mb-2'}>
        {dateLabel}
      </h4>

      {sorted.length === 0 ? (
        <p className="text-label-md text-on-surface-variant">{t('attendance.details.noSegmentsDay')}</p>
      ) : (
        <div className="space-y-2">
          {sorted.map((seg, i) => (
            <Fragment key={seg.id}>
              <SegmentRow seg={seg} idx={i} isLast={i === sorted.length - 1} t={t} />
              {gaps.find(g => g.afterIdx === i) && (
                <GapRow
                  minutes={gaps.find(g => g.afterIdx === i)!.minutes}
                  covered={gapHasCoveringCredit(date, credits)}
                  t={t}
                />
              )}
            </Fragment>
          ))}
        </div>
      )}

      {/* Credits for the day */}
      <div className="mt-4">
        <p className="text-label-md font-semibold text-on-surface-variant mb-2">
          {t('attendance.details.creditsHeader', { count: credits.length })}
        </p>
        {credits.length === 0 ? (
          <p className="text-label-sm text-on-surface-variant ms-2">{t('attendance.details.noCredits')}</p>
        ) : (
          <ul className="ms-2 space-y-1">
            {credits.map(c => (
              <li key={`${c.date}-${c.minutes}-${c.mode}`} className="text-label-md text-on-surface flex items-center gap-2">
                <span className="material-symbols-outlined text-base text-success">check_circle</span>
                <span>
                  <span className="numeric font-semibold">{c.minutes}</span> {t('attendance.adj.minutes')}
                  {' · '}
                  <span className="text-on-surface-variant">{t(`attendance.details.creditMode.${c.mode || 'leave'}`)}</span>
                </span>
              </li>
            ))}
          </ul>
        )}
      </div>

      {/* Math */}
      <div className="mt-4 bg-surface-container-low/50 rounded-md p-3 text-label-md">
        <CalcRow label={t('attendance.details.calc.late')} value={lateMin} hint={t('attendance.details.hint.late')} t={t} />
        <CalcRow label={t('attendance.details.calc.early')} value={earlyMin} hint={t('attendance.details.hint.early')} t={t} />
        <CalcRow label={t('attendance.details.calc.gap')} value={gapMin} hint={t('attendance.details.hint.gap')} t={t} />
        <div className="border-t border-outline-variant/30 my-2" />
        <CalcRow label={t('attendance.details.calc.raw')} value={rawMissing} bold t={t} />
        <CalcRow label={t('attendance.details.calc.credit')} value={-totalCredit} hint={t('attendance.details.hint.credit')} t={t} />
        <div className="border-t border-outline-variant/30 my-2" />
        <CalcRow
          label={t('attendance.details.calc.missing')}
          value={effective}
          bold
          color={effective > 5 ? 'error' : effective > 0 ? 'warning' : 'success'}
          t={t}
        />
      </div>
    </div>
  )
}

function SegmentRow({ seg, idx, isLast, t }: { seg: AttendanceRecord; idx: number; isLast: boolean; t: TFn }) {
  const isOpen = !seg.checkOutAt
  const late = (idx === 0) ? Math.max(0, seg.lateMinutes ?? 0) : 0
  const early = (isLast && !isOpen) ? Math.max(0, -(seg.checkOutLateMinutes ?? 0)) : 0
  const tags: string[] = []
  if (late > 0) tags.push(t('attendance.details.tag.late', { n: late }))
  if (early > 0) tags.push(t('attendance.details.tag.early', { n: early }))
  if (isOpen) tags.push(t('attendance.details.tag.open'))

  return (
    <div className="flex items-start gap-3 ps-2">
      <div className="flex flex-col items-center mt-0.5">
        <span className="w-2.5 h-2.5 rounded-full bg-primary" />
        {/* vertical connector to next item — drawn even when next is a Gap */}
        <span className="w-px flex-1 bg-outline-variant/40 mt-1 min-h-[10px]" />
      </div>
      <div className="flex-1">
        <p className="text-body-sm text-on-surface">
          <span className="font-semibold numeric" dir="ltr">{fmtTime(seg.checkInAt)}</span>
          <span className="mx-2 text-on-surface-variant">→</span>
          <span className="font-semibold numeric" dir="ltr">{fmtTime(seg.checkOutAt)}</span>
          <span className="ms-2 text-label-sm text-on-surface-variant">{t('attendance.details.segNum', { n: idx + 1 })}</span>
        </p>
        {tags.length > 0 && (
          <div className="mt-1 flex flex-wrap gap-1.5">
            {tags.map((tag, i) => (
              <span key={i} className="px-2 py-0.5 rounded-full bg-warning/10 text-warning text-label-sm font-medium">{tag}</span>
            ))}
          </div>
        )}
      </div>
    </div>
  )
}

function GapRow({ minutes, covered, t }: { minutes: number; covered: boolean; t: TFn }) {
  return (
    <div className="flex items-start gap-3 ps-2">
      <div className="flex flex-col items-center">
        <span className="w-2.5 h-2.5 rounded-full bg-warning/40" />
        <span className="w-px flex-1 bg-outline-variant/40 mt-1 min-h-[10px]" />
      </div>
      <div className={`flex-1 px-3 py-2 rounded-md text-label-md ${covered ? 'bg-success/5 border border-success/20' : 'bg-warning/5 border border-warning/30'}`}>
        <p className={covered ? 'text-success' : 'text-warning'}>
          <span className="font-semibold numeric">{minutes}</span> {t('attendance.adj.minutes')} {t('attendance.details.gapLabel')}
          {' — '}
          {covered ? t('attendance.details.gapCovered') : t('attendance.details.gapNotCovered')}
        </p>
      </div>
    </div>
  )
}

function CalcRow({
  label, value, hint, bold, color, t,
}: {
  label: string
  value: number
  hint?: string
  bold?: boolean
  color?: 'success' | 'warning' | 'error'
  t: TFn
}) {
  const colorCls =
    color === 'error' ? 'text-error' :
    color === 'warning' ? 'text-warning' :
    color === 'success' ? 'text-success' :
    'text-on-surface'
  const sign = value < 0 ? '−' : value > 0 ? '+' : ''
  const abs = Math.abs(value)
  return (
    <div className="flex items-baseline justify-between gap-3 py-0.5">
      <div className="flex-1">
        <span className={`${bold ? 'font-semibold' : ''} ${colorCls}`}>{label}</span>
        {hint && <span className="ms-2 text-label-sm text-on-surface-variant">{hint}</span>}
      </div>
      <span className={`numeric ${bold ? 'font-bold' : 'font-semibold'} ${colorCls}`}>
        {sign}{abs} {t('attendance.adj.minutes')}
      </span>
    </div>
  )
}

function MonthlyTotals({
  row, dates, segsByDate, t,
}: {
  row: EmpRow
  dates: string[]
  segsByDate: Map<string, AttendanceRecord[]>
  t: TFn
}) {
  let totalLate = 0, totalEarly = 0, totalGap = 0
  for (const d of dates) {
    const segs = segsByDate.get(d) ?? []
    if (segs.length === 0) continue
    const last = segs[segs.length - 1]
    const isOpen = !last.checkOutAt
    totalLate += Math.max(0, segs[0]?.lateMinutes ?? 0)
    totalEarly += isOpen ? 0 : Math.max(0, -(last.checkOutLateMinutes ?? 0))
    totalGap += computeGaps(segs).reduce((s, g) => s + g.minutes, 0)
  }
  const totalCredit = row.credits.reduce((s, c) => s + c.minutes, 0)
  const rawMissing = totalLate + totalEarly + totalGap
  const effective = Math.max(0, rawMissing - totalCredit)
  return (
    <div className="border-t border-outline-variant/30 pt-4">
      <h4 className="text-body-md font-semibold text-on-surface mb-2">{t('attendance.details.monthlyTotals')}</h4>
      <div className="bg-surface-container-low/50 rounded-md p-3 text-label-md">
        <CalcRow label={t('attendance.details.calc.late')} value={totalLate} t={t} />
        <CalcRow label={t('attendance.details.calc.early')} value={totalEarly} t={t} />
        <CalcRow label={t('attendance.details.calc.gap')} value={totalGap} t={t} />
        <div className="border-t border-outline-variant/30 my-2" />
        <CalcRow label={t('attendance.details.calc.raw')} value={rawMissing} bold t={t} />
        <CalcRow label={t('attendance.details.calc.credit')} value={-totalCredit} t={t} />
        <div className="border-t border-outline-variant/30 my-2" />
        <CalcRow
          label={t('attendance.details.calc.missingMonth')}
          value={effective}
          bold
          color={effective > row.monthlyLimit ? 'error' : effective > 0 ? 'warning' : 'success'}
          t={t}
        />
      </div>
    </div>
  )
}

// Color map for the 5 monthly states — each visually distinct
const MONTHLY_KIND_COLOR: Record<'present' | 'withinGrace' | 'late' | 'exceeded' | 'lateAndExceeded', string> = {
  present:          'bg-green-100 text-green-700',
  withinGrace:      'bg-yellow-100 text-yellow-800',
  late:             'bg-orange-100 text-orange-700',
  exceeded:         'bg-red-100 text-red-700',
  lateAndExceeded:  'bg-purple-200 text-purple-800 font-semibold',
}
const KIND_KEY: Record<'present' | 'withinGrace' | 'late' | 'exceeded' | 'lateAndExceeded', string> = {
  present:          'attendance.pill.present',
  withinGrace:      'attendance.pill.withinGrace',
  late:             'attendance.pill.late',
  exceeded:         'attendance.pill.exceeded',
  lateAndExceeded:  'attendance.pill.lateAndExceeded',
}

function PrevStatusPill({ kind, t }: { kind: EmpRow['prevStatus']; t: (k: string) => string }) {
  if (kind === 'noData') {
    return <span className="text-on-surface-variant">—</span>
  }
  return <span className={`px-2.5 py-1 rounded-full text-label-sm font-medium ${MONTHLY_KIND_COLOR[kind]}`}>{t(KIND_KEY[kind])}</span>
}

function StatusPill({ row, granularity, t }: { row: EmpRow; granularity: Granularity; t: (k: string) => string }) {
  if (row.isOnLeave) {
    return <span className="px-2.5 py-1 rounded-full bg-info/10 text-info text-label-sm font-medium">{t('attendance.pill.onLeave')}</span>
  }
  if (row.isAbsent) {
    return <span className="px-2.5 py-1 rounded-full bg-warning/10 text-warning text-label-sm font-medium">{t('attendance.pill.absent')}</span>
  }
  if (granularity === 'monthly') {
    return <span className={`px-2.5 py-1 rounded-full text-label-sm font-medium ${MONTHLY_KIND_COLOR[row.monthlyKind]}`}>{t(KIND_KEY[row.monthlyKind])}</span>
  }
  // Daily view — uses dayMissing
  if (row.dayMissing > DAILY_GRACE_MIN) {
    return <span className="px-2.5 py-1 rounded-full bg-error/10 text-error text-label-sm font-medium">{t('attendance.pill.lateDaily')}</span>
  }
  if (row.dayMissing > 0) {
    return <span className="px-2.5 py-1 rounded-full bg-yellow-50 text-yellow-700 text-label-sm font-medium">{t('attendance.pill.withinGrace')}</span>
  }
  return <span className="px-2.5 py-1 rounded-full bg-emerald-50 text-emerald-700 text-label-sm font-medium">{t('attendance.pill.present')}</span>
}
