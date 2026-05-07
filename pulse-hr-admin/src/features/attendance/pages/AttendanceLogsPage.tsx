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
import { attendanceService, type AttendanceRecord, type AttendanceCredit, type AttendanceLeavePunch } from '../../../services/attendance'
import { employeeService, type ApiEmployee } from '../../../services/employees'
import { leavesService, earlyLeavesService } from '../../../services/leaves'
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

/**
 * Phase 15: server provides effectiveMissing directly (late + early + leaveOverrun
 * minus credits). The previous client-side gap+credit allocation is retired.
 * We keep the helper for callsite ergonomics — it now just reads the field.
 */
function computeMissing(r: AttendanceRecord) {
  return r.effectiveMissing ?? 0
}
/** "Extra" minutes (early arrival or staying past closing) — kept for the net balance calc. */
function computeExtra(r: AttendanceRecord) {
  return Math.max(0, -(r.lateMinutes ?? 0)) + Math.max(0, (r.earlyMinutes ?? 0) === 0 ? 0 : 0)
}

/**
 * Difference between two ISO timestamps in floored minutes of wall-clock time.
 * Reverted from the floor-each-side variant per user preference: a 2:45 raw
 * delta reads as 2 min, not 3.
 */
function diffMinutes(prevOutIso: string, currInIso: string): number {
  return Math.floor((new Date(currInIso).getTime() - new Date(prevOutIso).getTime()) / 60000)
}

/** Sum of inter-segment gaps for a day. Trailing open segments contribute nothing. */
function gapMinutesForDay(sortedSegs: AttendanceRecord[]): number {
  if (sortedSegs.length <= 1) return 0
  let total = 0
  for (let i = 1; i < sortedSegs.length; i++) {
    const prevOut = sortedSegs[i - 1].checkOutAt
    const currIn = sortedSegs[i].checkInAt
    if (!prevOut || !currIn) continue
    const mins = diffMinutes(prevOut, currIn)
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
    // Group raw segments by (employee, date) so each (employee, day) becomes
    // ONE bucket entry — not one per segment. Otherwise a day with 6 QR scans
    // contributes 6 rows, inflating the denominator and trashing the percentages.
    const items = monthAttendance?.items ?? []
    const segsByEmpDay = new Map<string, AttendanceRecord[]>()
    for (const r of items) {
      const key = `${r.employeeId}|${r.date}`
      if (!segsByEmpDay.has(key)) segsByEmpDay.set(key, [])
      segsByEmpDay.get(key)!.push(r)
    }

    // Same-day credits index — for the proper effective-missing calc.
    const creditByEmpDay = new Map<string, number>()
    for (const c of (creditsData ?? [])) {
      if (c.date < monthBounds.from || c.date > monthBounds.to) continue
      const key = `${c.employeeId}|${c.date}`
      creditByEmpDay.set(key, (creditByEmpDay.get(key) ?? 0) + c.minutes)
    }

    let bucket0to5 = 0, bucket6to15 = 0, bucketOver15 = 0
    const lateCountByEmp = new Map<string, number>()
    for (const [key, segs] of segsByEmpDay) {
      const [empId] = key.split('|')
      const sorted = [...segs].sort((a, b) =>
        (a.checkInAt ?? '').localeCompare(b.checkInAt ?? ''))
      const first = sorted[0]
      const last = sorted[sorted.length - 1]
      const isOpen = !last.checkOutAt
      const late  = Math.max(0, first?.lateMinutes ?? 0)
      const early = isOpen ? 0 : Math.max(0, -(last?.checkOutLateMinutes ?? 0))
      const gap   = computeGaps(sorted).reduce((s, g) => s + g.minutes, 0)
      const raw   = late + early + gap
      const credit = creditByEmpDay.get(key) ?? 0
      const eff = Math.max(0, raw - credit)

      if (eff <= 5) bucket0to5++
      else if (eff <= 15) bucket6to15++
      else bucketOver15++

      if (eff > DAILY_GRACE_MIN) {
        lateCountByEmp.set(empId, (lateCountByEmp.get(empId) ?? 0) + 1)
      }
    }

    const totalDays = segsByEmpDay.size      // unique (employee, date) pairs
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
  }, [monthAttendance, employeesData, creditsData, monthBounds.from, monthBounds.to])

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
                          onChanged={() => qc.invalidateQueries({ queryKey: ['attendance-page'] })}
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

/** Inter-segment gaps for a single sorted-by-checkInAt list. Uses the same
 *  displayed-minute precision as gapMinutesForDay so the panel and the column
 *  agree on the totals. */
function computeGaps(sorted: AttendanceRecord[]): Array<{ minutes: number; afterIdx: number }> {
  const gaps: Array<{ minutes: number; afterIdx: number }> = []
  for (let i = 1; i < sorted.length; i++) {
    const prevOut = sorted[i - 1].checkOutAt
    const currIn = sorted[i].checkInAt
    if (!prevOut || !currIn) continue
    const mins = diffMinutes(prevOut, currIn)
    if (mins > 0) gaps.push({ minutes: mins, afterIdx: i - 1 })
  }
  return gaps
}

type GapCoverage = 'full' | 'partial' | 'none'
interface AllocatedGap {
  minutes: number
  afterIdx: number
  coveredMinutes: number   // 0 ≤ x ≤ minutes
  uncoveredMinutes: number // = minutes − coveredMinutes
  status: GapCoverage
}

/**
 * Walks the gaps in chronological order, draining the day's credit pool to
 * cover each gap's minutes greedily. The total covered cannot exceed the
 * credit pool, and any leftover credit can still offset late/early minutes
 * in the final math (handled by the caller).
 *
 * This is the honest version of the previous gapHasCoveringCredit heuristic
 * — gap N now correctly knows whether the credit already got spent on gap N−1.
 */
function allocateCreditsToGaps(gaps: Array<{ minutes: number; afterIdx: number }>, totalCredit: number): {
  allocated: AllocatedGap[]
  creditUsedByGaps: number
  creditRemaining: number
} {
  let remaining = Math.max(0, totalCredit)
  const allocated: AllocatedGap[] = gaps.map(g => {
    const covered = Math.min(g.minutes, remaining)
    remaining -= covered
    const uncovered = g.minutes - covered
    return {
      ...g,
      coveredMinutes: covered,
      uncoveredMinutes: uncovered,
      status: uncovered === 0 ? 'full' : covered > 0 ? 'partial' : 'none',
    }
  })
  return {
    allocated,
    creditUsedByGaps: totalCredit - remaining,
    creditRemaining: remaining,
  }
}

function DetailsPanel({
  row,
  granularity,
  date,
  isAr,
  t,
  onChanged,
}: {
  row: EmpRow
  granularity: Granularity
  date: string
  isAr: boolean
  t: TFn
  onChanged: () => void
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

  if (granularity === 'daily') {
    const segs = segsByDate.get(date) ?? []
    if (segs.length === 0) {
      return (
        <div className="bg-white rounded-lg border border-outline-variant/30 p-5">
          <p className="text-body-sm text-on-surface-variant">{t('attendance.details.noSegments')}</p>
        </div>
      )
    }
    return (
      <DailyDetails
        name={row.employee.displayName}
        date={date}
        segs={segs}
        isAr={isAr}
        t={t}
        onChanged={onChanged}
      />
    )
  }

  // Monthly mode
  const allDates = [...new Set<string>([...segsByDate.keys(), ...row.credits.map(c => c.date)])].sort()
  if (allDates.length === 0) {
    return (
      <div className="bg-white rounded-lg border border-outline-variant/30 p-5">
        <p className="text-body-sm text-on-surface-variant">{t('attendance.details.noSegments')}</p>
      </div>
    )
  }
  return (
    <MonthlyDetails
      name={row.employee.displayName}
      monthDate={date}
      dates={allDates}
      segsByDate={segsByDate}
      credits={row.credits}
      monthlyLimit={row.monthlyLimit}
      isAr={isAr}
      t={t}
    />
  )
}

// ─── Daily mode: Phase 15 day envelope + leaves table + math ledger ───
//
// Data shape comes from the server: one AttendanceRecord per day with an
// embedded leaves[] array (each leave carries Actual Out/In timestamps + GPS
// in-range flags). No more segments, no more gap math.
function DailyDetails({
  name, date, segs, isAr, t, onChanged,
}: {
  name: string
  date: string
  segs: AttendanceRecord[]      // length 0 or 1 in Phase 15
  isAr: boolean
  t: TFn
  onChanged: () => void          // refetch after Cancel / MarkTaken
}) {
  const record = segs[0]
  const leaves = (record?.leaves ?? []).filter(l => l.status !== 'Rejected')

  const lateMin = record?.lateMinutes ?? 0
  const earlyMin = record?.earlyMinutes ?? 0
  const overrunMin = record?.leaveOverrunMinutes ?? 0
  const effective = record?.effectiveMissing ?? 0

  const dateLabel = new Date(date).toLocaleDateString(isAr ? 'ar' : 'en', {
    weekday: 'long', month: 'short', day: 'numeric', year: 'numeric',
  })

  return (
    <div className="bg-white rounded-lg border border-outline-variant/30 overflow-hidden" dir={isAr ? 'rtl' : 'ltr'}>
      {/* Header */}
      <div className="px-5 py-3 border-b border-outline-variant/20 bg-surface-container-low/30">
        <h3 className="text-body-md font-semibold text-on-surface">{t('attendance.details.title', { name })}</h3>
        <p className="text-label-sm text-on-surface-variant mt-0.5">{dateLabel}</p>
      </div>

      {/* KPI strip — late + early + leaveOverrun + effective. */}
      <div className="grid grid-cols-2 sm:grid-cols-4 gap-2 p-3 bg-surface-container-low/20">
        <KpiChip label={t('attendance.details.calc.late')} value={lateMin} unit={t('attendance.adj.minutes')} tone={lateMin > 0 ? 'warning' : 'muted'} />
        <KpiChip label={t('attendance.details.calc.early')} value={earlyMin} unit={t('attendance.adj.minutes')} tone={earlyMin > 0 ? 'warning' : 'muted'} />
        <KpiChip label={t('attendance.details.kpi.leaveOverrun')} value={overrunMin} unit={t('attendance.adj.minutes')} tone={overrunMin > 0 ? 'warning' : 'muted'} />
        <KpiChip label={t('attendance.details.calc.missing')} value={effective} unit={t('attendance.adj.minutes')} tone={effective > 5 ? 'error' : effective > 0 ? 'warning' : 'success'} />
      </div>

      {/* 2-column grid */}
      <div className="grid grid-cols-1 lg:grid-cols-2 gap-0">
        {/* LEFT — day envelope + leaves */}
        <div className="p-5 space-y-5 lg:border-e border-outline-variant/30">
          <Section title={t('attendance.details.section.envelope')} hint={t('attendance.details.hint.envelope')}>
            <DayEnvelopeStrip record={record} isAr={isAr} t={t} />
          </Section>

          <Section title={t('attendance.details.section.leaves', { count: leaves.length })} hint={t('attendance.details.hint.leaves')}>
            <LeavesTable leaves={leaves} t={t} onChanged={onChanged} />
          </Section>
        </div>

        {/* RIGHT — math ledger */}
        <div className="p-5 lg:bg-surface-container-low/20">
          <Section title={t('attendance.details.section.math')} hint={t('attendance.details.hint.mathV15')}>
            <MathLedger
              late={lateMin}
              early={earlyMin}
              overrun={overrunMin}
              effective={effective}
              effectiveColor={effective > 5 ? 'error' : effective > 0 ? 'warning' : 'success'}
              effectiveLabel={t('attendance.details.calc.missing')}
              t={t}
            />
          </Section>
        </div>
      </div>
    </div>
  )
}

// ─── Day envelope: WorkStart -- CheckIn -- [leave chips] -- CheckOut -- WorkEnd ───
function DayEnvelopeStrip({ record, isAr, t }: { record?: AttendanceRecord; isAr: boolean; t: TFn }) {
  if (!record) return <p className="text-label-md text-on-surface-variant">{t('attendance.details.noEnvelope')}</p>
  const isOpen = !record.checkOutAt
  return (
    <div className="border border-outline-variant/30 rounded-md p-4 bg-white" dir={isAr ? 'rtl' : 'ltr'}>
      <div className="flex items-center gap-3 flex-wrap">
        <Pill label={t('attendance.details.col.checkIn')} value={fmtTime(record.checkInAt)} ok={record.isWithinGeo} t={t} />
        <span className="text-on-surface-variant" aria-hidden>—</span>
        <Pill
          label={t('attendance.details.col.checkOut')}
          value={isOpen ? '…' : fmtTime(record.checkOutAt)}
          ok={isOpen ? null : (record.isCheckOutWithinGeo ?? null)}
          t={t}
        />
      </div>
      {isOpen && (
        <p className="mt-3 text-label-sm text-on-surface-variant">
          {t('attendance.details.envelopeOpen')}
        </p>
      )}
    </div>
  )
}

function Pill({ label, value, ok, t }: { label: string; value: string; ok: boolean | null; t: TFn }) {
  // ok === null means we don't have a geofence reading yet (open day, manual mark).
  const tone = ok === true
    ? 'bg-success/5 border-success/30 text-success'
    : ok === false
      ? 'bg-error/5 border-error/30 text-error'
      : 'bg-surface-container-low border-outline-variant/30 text-on-surface'
  return (
    <div className={`inline-flex items-center gap-2 rounded-md border px-3 py-2 ${tone}`}>
      <span className="text-label-sm opacity-75">{label}</span>
      <span className="numeric font-semibold" dir="ltr">{value}</span>
      {ok === true && <span className="material-symbols-outlined text-base">check_circle</span>}
      {ok === false && <span className="material-symbols-outlined text-base">location_off</span>}
    </div>
  )
}

// ─── Leaves table: per-leave bookend rows with Mark-Taken / Cancel actions ───
function LeavesTable({
  leaves, t, onChanged,
}: {
  leaves: AttendanceLeavePunch[]
  t: TFn
  onChanged: () => void
}) {
  const [busy, setBusy] = useState<string | null>(null)

  if (leaves.length === 0) {
    return <p className="text-label-md text-on-surface-variant">{t('attendance.details.noLeaves')}</p>
  }

  const onCancel = async (id: string) => {
    setBusy(id)
    try { await earlyLeavesService.cancel(id); onChanged() }
    catch (e: unknown) { /* swallow — caller refreshes either way */ }
    finally { setBusy(null) }
  }
  const onMarkTaken = async (id: string) => {
    setBusy(id)
    try { await earlyLeavesService.markTaken(id); onChanged() }
    catch (e: unknown) { /* same */ }
    finally { setBusy(null) }
  }

  return (
    <table className="w-full text-label-md border border-outline-variant/30 rounded-md overflow-hidden">
      <thead className="bg-surface-container-low/40">
        <tr className="text-on-surface-variant">
          <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.planned')}</th>
          <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.actualOut')}</th>
          <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.actualIn')}</th>
          <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.kindStatus')}</th>
          <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.actions')}</th>
        </tr>
      </thead>
      <tbody className="divide-y divide-outline-variant/20">
        {leaves.map(l => {
          const noActuals = l.actualOutAt == null && l.actualInAt == null
          const canCancel  = l.status === 'Approved' && noActuals
          const canMark    = l.status === 'Approved' && noActuals
          const isCancelled = l.status === 'Cancelled'
          return (
            <tr key={l.id} className={isCancelled ? 'opacity-60' : ''}>
              <td className="px-2 py-2 text-center numeric text-on-surface" dir="ltr">
                {l.startTime} → {l.endTime} <span className="text-label-sm text-on-surface-variant">({l.minutes}m)</span>
              </td>
              <td className="px-2 py-2 text-center" dir="ltr">
                <ScanCell iso={l.actualOutAt ?? null} ok={l.actualOutInRange ?? null} t={t} />
              </td>
              <td className="px-2 py-2 text-center" dir="ltr">
                <ScanCell iso={l.actualInAt ?? null} ok={l.actualInInRange ?? null} t={t} />
              </td>
              <td className="px-2 py-2 text-center">
                <span className={`inline-block px-2 py-0.5 rounded-full text-label-sm font-medium ${
                  l.status === 'Approved'   ? 'bg-success/10 text-success' :
                  l.status === 'Cancelled'  ? 'bg-on-surface-variant/10 text-on-surface-variant' :
                                              'bg-warning/10 text-warning'
                }`}>
                  {t(`attendance.details.kindLabel.${l.kind}`, { defaultValue: l.kind })}
                  {' · '}
                  {t(`leave.statuses.${l.status}`, { defaultValue: l.status })}
                </span>
              </td>
              <td className="px-2 py-2 text-center whitespace-nowrap">
                {canMark && (
                  <button
                    onClick={() => onMarkTaken(l.id)}
                    disabled={busy === l.id}
                    className="px-2 py-1 rounded-md text-label-sm bg-success/10 text-success hover:bg-success/20 disabled:opacity-50 mx-1"
                    title={t('attendance.details.action.markTakenTooltip')}
                  >
                    {t('attendance.details.action.markTaken')}
                  </button>
                )}
                {canCancel && (
                  <button
                    onClick={() => onCancel(l.id)}
                    disabled={busy === l.id}
                    className="px-2 py-1 rounded-md text-label-sm bg-error/10 text-error hover:bg-error/20 disabled:opacity-50 mx-1"
                    title={t('attendance.details.action.cancelTooltip')}
                  >
                    {t('attendance.details.action.cancel')}
                  </button>
                )}
                {!canMark && !canCancel && <span className="text-on-surface-variant">—</span>}
              </td>
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}

function ScanCell({ iso, ok, t }: { iso: string | null; ok: boolean | null; t: TFn }) {
  if (!iso) return <span className="text-on-surface-variant">—</span>
  const tone = ok === true ? 'text-success' : ok === false ? 'text-error' : 'text-on-surface'
  const icon = ok === true ? 'check_circle' : ok === false ? 'location_off' : 'edit'
  const tip = ok === true ? t('attendance.details.scanned')
            : ok === false ? t('attendance.details.outOfRange')
            : t('attendance.details.manual')
  return (
    <span className={`inline-flex items-center gap-1.5 numeric ${tone}`} title={tip}>
      <span className="material-symbols-outlined text-base">{icon}</span>
      {fmtTime(iso)}
    </span>
  )
}

// ─── Monthly mode: KPI strip + per-day table + monthly math ledger ───
function MonthlyDetails({
  name, monthDate, dates, segsByDate, credits, monthlyLimit, isAr, t,
}: {
  name: string
  monthDate: string
  dates: string[]
  segsByDate: Map<string, AttendanceRecord[]>
  credits: AttendanceCredit[]
  monthlyLimit: number
  isAr: boolean
  t: TFn
}) {
  // Per-day rollup
  const days = dates.map(d => {
    const segs = segsByDate.get(d) ?? []
    const last = segs[segs.length - 1]
    const isOpen = last && !last.checkOutAt
    const dayCredits = credits.filter(c => c.date === d)
    const late = Math.max(0, segs[0]?.lateMinutes ?? 0)
    const early = isOpen || segs.length === 0 ? 0 : Math.max(0, -(last.checkOutLateMinutes ?? 0))
    const gap = computeGaps(segs).reduce((s, g) => s + g.minutes, 0)
    const credit = dayCredits.reduce((s, c) => s + c.minutes, 0)
    const raw = late + early + gap
    const missing = Math.max(0, raw - credit)
    return {
      date: d,
      segCount: segs.length,
      checkIn: segs[0]?.checkInAt,
      checkOut: isOpen ? null : last?.checkOutAt ?? null,
      late, early, gap, credit, missing,
    }
  })

  // Totals
  const totLate = days.reduce((s, d) => s + d.late, 0)
  const totEarly = days.reduce((s, d) => s + d.early, 0)
  const totGap = days.reduce((s, d) => s + d.gap, 0)
  const totCredit = days.reduce((s, d) => s + d.credit, 0)
  const totRaw = totLate + totEarly + totGap
  const totMissing = Math.max(0, totRaw - totCredit)

  const monthLabel = new Date(monthDate).toLocaleDateString(isAr ? 'ar' : 'en', { month: 'long', year: 'numeric' })

  return (
    <div className="bg-white rounded-lg border border-outline-variant/30 overflow-hidden" dir={isAr ? 'rtl' : 'ltr'}>
      <div className="px-5 py-3 border-b border-outline-variant/20 bg-surface-container-low/30">
        <h3 className="text-body-md font-semibold text-on-surface">{t('attendance.details.title', { name })}</h3>
        <p className="text-label-sm text-on-surface-variant mt-0.5">{monthLabel}</p>
      </div>

      {/* KPI strip */}
      <div className="grid grid-cols-2 sm:grid-cols-5 gap-2 p-3 bg-surface-container-low/20">
        <KpiChip label={t('attendance.details.kpi.daysWorked')} value={days.filter(d => d.segCount > 0).length} />
        <KpiChip label={t('attendance.details.kpi.totalLate')} value={totLate} unit={t('attendance.adj.minutes')} tone={totLate > 0 ? 'warning' : 'muted'} />
        <KpiChip label={t('attendance.details.kpi.totalGap')} value={totGap} unit={t('attendance.adj.minutes')} tone={totGap > 0 ? 'warning' : 'muted'} />
        <KpiChip label={t('attendance.details.kpi.totalCredit')} value={totCredit} unit={t('attendance.adj.minutes')} tone={totCredit > 0 ? 'success' : 'muted'} />
        <KpiChip label={t('attendance.details.kpi.totalMissing')} value={totMissing} unit={t('attendance.adj.minutes')} tone={totMissing > monthlyLimit ? 'error' : totMissing > 0 ? 'warning' : 'success'} />
      </div>

      {/* Per-day grid */}
      <div className="p-5 border-b border-outline-variant/20">
        <Section title={t('attendance.details.section.dayByDay')} hint={t('attendance.details.hint.dayByDay')}>
          <div className="overflow-x-auto">
            <table className="w-full text-label-md">
              <thead>
                <tr className="border-b border-outline-variant/30 text-on-surface-variant">
                  <th className="text-start px-2 py-2 font-semibold">{t('attendance.details.col.date')}</th>
                  <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.segs')}</th>
                  <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.checkIn')}</th>
                  <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.checkOut')}</th>
                  <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.late')}</th>
                  <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.early')}</th>
                  <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.gap')}</th>
                  <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.credit')}</th>
                  <th className="text-center px-2 py-2 font-semibold">{t('attendance.details.col.missing')}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-outline-variant/20">
                {days.map(d => {
                  const dayLabel = new Date(d.date).toLocaleDateString(isAr ? 'ar' : 'en', { month: 'short', day: 'numeric' })
                  const missTone = d.missing > 5 ? 'text-error' : d.missing > 0 ? 'text-warning' : 'text-on-surface-variant'
                  return (
                    <tr key={d.date} className="hover:bg-surface-container/30">
                      <td className="px-2 py-2 numeric text-on-surface" dir="ltr">{dayLabel}</td>
                      <td className="px-2 py-2 text-center numeric text-on-surface-variant">{d.segCount}</td>
                      <td className="px-2 py-2 text-center numeric text-on-surface-variant" dir="ltr">{fmtTime(d.checkIn)}</td>
                      <td className="px-2 py-2 text-center numeric text-on-surface-variant" dir="ltr">{fmtTime(d.checkOut)}</td>
                      <td className="px-2 py-2 text-center numeric text-on-surface-variant">{d.late || '—'}</td>
                      <td className="px-2 py-2 text-center numeric text-on-surface-variant">{d.early || '—'}</td>
                      <td className={`px-2 py-2 text-center numeric ${d.gap > 0 ? 'text-warning font-medium' : 'text-on-surface-variant'}`}>{d.gap || '—'}</td>
                      <td className={`px-2 py-2 text-center numeric ${d.credit > 0 ? 'text-success font-medium' : 'text-on-surface-variant'}`}>{d.credit || '—'}</td>
                      <td className={`px-2 py-2 text-center numeric font-semibold ${missTone}`}>{d.missing || '—'}</td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        </Section>
      </div>

      {/* Monthly math */}
      <div className="p-5 lg:bg-surface-container-low/20">
        <Section title={t('attendance.details.section.monthMath')} hint={t('attendance.details.hint.math')}>
          <MathLedger
            late={totLate}
            early={totEarly}
            gap={totGap}
            credit={totCredit}
            effective={totMissing}
            effectiveColor={totMissing > monthlyLimit ? 'error' : totMissing > 0 ? 'warning' : 'success'}
            effectiveLabel={t('attendance.details.calc.missingMonth')}
            t={t}
          />
        </Section>
      </div>
    </div>
  )
}

// ─── Sub-components ──────────────────────────────────────────────────────────

function Section({ title, hint, children }: { title: string; hint?: string; children: React.ReactNode }) {
  return (
    <div>
      <div className="flex items-baseline justify-between mb-2">
        <h4 className="text-body-sm font-semibold text-on-surface">{title}</h4>
        {hint && <p className="text-label-sm text-on-surface-variant">{hint}</p>}
      </div>
      {children}
    </div>
  )
}

function KpiChip({ label, value, unit, tone = 'muted' }: {
  label: string
  value: number
  unit?: string
  tone?: 'muted' | 'success' | 'warning' | 'error'
}) {
  const cls =
    tone === 'error' ? 'bg-error/5 border-error/30 text-error' :
    tone === 'warning' ? 'bg-warning/5 border-warning/30 text-warning' :
    tone === 'success' ? 'bg-success/5 border-success/30 text-success' :
    'bg-surface-container-low border-outline-variant/30 text-on-surface'
  return (
    <div className={`rounded-md border px-3 py-2 ${cls}`}>
      <p className="text-label-sm opacity-75">{label}</p>
      <p className="text-h4 font-bold numeric leading-tight">
        {value}
        {unit && <span className="text-label-md ms-1 opacity-75 font-normal">{unit}</span>}
      </p>
    </div>
  )
}

function SegmentsTable({ segs, t }: { segs: AttendanceRecord[]; t: TFn }) {
  if (segs.length === 0) return <p className="text-label-md text-on-surface-variant">{t('attendance.details.noSegmentsDay')}</p>
  // Floor wall-clock seconds in each segment to its minute first so the
  // duration matches "Out − In" the user sees (e.g. 10:44:30 → 10:50:15 = 6).
  const segDurationMin = (s: AttendanceRecord): number | null => {
    if (!s.checkInAt || !s.checkOutAt) return null
    const inMin = Math.floor(new Date(s.checkInAt).getTime() / 60000)
    const outMin = Math.floor(new Date(s.checkOutAt).getTime() / 60000)
    return Math.max(0, outMin - inMin)
  }
  return (
    <table className="w-full text-label-md border border-outline-variant/30 rounded-md overflow-hidden">
      <thead className="bg-surface-container-low/40">
        <tr className="text-on-surface-variant">
          <th className="text-center px-3 py-2 font-semibold">#</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.checkIn')}</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.checkOut')}</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.duration')}</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.late')}</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.early')}</th>
        </tr>
      </thead>
      <tbody className="divide-y divide-outline-variant/20">
        {segs.map((s, i) => {
          const isLast = i === segs.length - 1
          const isOpen = !s.checkOutAt
          const late = i === 0 ? Math.max(0, s.lateMinutes ?? 0) : 0
          const early = (isLast && !isOpen) ? Math.max(0, -(s.checkOutLateMinutes ?? 0)) : 0
          const dur = segDurationMin(s)
          // "Instant" rows (in === out same minute) are the QR scan-in/scan-out
          // testing pattern. Mute them so real-work rows pop visually.
          const isInstant = !isOpen && dur === 0
          const rowCls = isInstant
            ? 'hover:bg-surface-container/20 text-on-surface-variant/70'
            : 'hover:bg-surface-container/20'
          return (
            <tr key={s.id} className={rowCls}>
              <td className="px-3 py-2 text-center numeric">{i + 1}</td>
              <td className="px-3 py-2 text-center numeric text-on-surface" dir="ltr">{fmtTime(s.checkInAt)}</td>
              <td className="px-3 py-2 text-center numeric text-on-surface" dir="ltr">
                {isOpen ? <span className="text-primary text-label-sm">{t('attendance.details.tag.openShort')}</span> : fmtTime(s.checkOutAt)}
              </td>
              <td className="px-3 py-2 text-center numeric">
                {isOpen
                  ? <span className="text-primary">…</span>
                  : dur === 0
                    ? <span className="text-on-surface-variant/60 text-label-sm">{t('attendance.details.tag.instant')}</span>
                    : <span className="text-on-surface font-medium">{dur} {t('attendance.adj.minutes')}</span>}
              </td>
              <td className={`px-3 py-2 text-center numeric ${late > 0 ? 'text-warning font-semibold' : 'text-on-surface-variant/60'}`}>{late || '—'}</td>
              <td className={`px-3 py-2 text-center numeric ${early > 0 ? 'text-warning font-semibold' : 'text-on-surface-variant/60'}`}>{early || '—'}</td>
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}

function GapsTable({ gaps, segs, t }: {
  gaps: AllocatedGap[]
  segs: AttendanceRecord[]
  t: TFn
}) {
  return (
    <table className="w-full text-label-md border border-outline-variant/30 rounded-md overflow-hidden">
      <thead className="bg-surface-container-low/40">
        <tr className="text-on-surface-variant">
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.between')}</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.from')}</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.to')}</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.duration')}</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.coverage')}</th>
        </tr>
      </thead>
      <tbody className="divide-y divide-outline-variant/20">
        {gaps.map(g => {
          const prev = segs[g.afterIdx]
          const next = segs[g.afterIdx + 1]
          // Coverage cell adapts to actual allocation: full = green, partial =
          // a both-toned cell showing covered/uncovered split, none = yellow.
          const coverageCell =
            g.status === 'full' ? (
              <span className="px-2 py-0.5 rounded-full bg-success/10 text-success text-label-sm font-medium">
                {t('attendance.details.gapCovered')}
              </span>
            ) : g.status === 'partial' ? (
              <span className="px-2 py-0.5 rounded-full bg-warning/10 text-warning text-label-sm font-medium">
                {t('attendance.details.gapPartial', { covered: g.coveredMinutes, uncovered: g.uncoveredMinutes })}
              </span>
            ) : (
              <span className="px-2 py-0.5 rounded-full bg-warning/10 text-warning text-label-sm font-medium">
                {t('attendance.details.gapNotCovered')}
              </span>
            )
          // Duration cell tones based on whether ANY of the gap is uncovered.
          const durationTone = g.uncoveredMinutes === 0 ? 'text-success' : 'text-warning'
          return (
            <tr key={g.afterIdx} className="hover:bg-surface-container/20">
              <td className="px-3 py-2 text-center numeric text-on-surface-variant">
                {g.afterIdx + 1} → {g.afterIdx + 2}
              </td>
              <td className="px-3 py-2 text-center numeric text-on-surface" dir="ltr">{fmtTime(prev?.checkOutAt)}</td>
              <td className="px-3 py-2 text-center numeric text-on-surface" dir="ltr">{fmtTime(next?.checkInAt)}</td>
              <td className={`px-3 py-2 text-center numeric font-semibold ${durationTone}`}>
                {g.minutes} {t('attendance.adj.minutes')}
              </td>
              <td className="px-3 py-2 text-center">{coverageCell}</td>
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}

function CreditsTable({ credits, t }: { credits: AttendanceCredit[]; t: TFn }) {
  if (credits.length === 0) return <p className="text-label-md text-on-surface-variant">{t('attendance.details.noCredits')}</p>
  return (
    <table className="w-full text-label-md border border-outline-variant/30 rounded-md overflow-hidden">
      <thead className="bg-surface-container-low/40">
        <tr className="text-on-surface-variant">
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.source')}</th>
          <th className="text-center px-3 py-2 font-semibold">{t('attendance.details.col.minutes')}</th>
        </tr>
      </thead>
      <tbody className="divide-y divide-outline-variant/20">
        {credits.map((c, i) => (
          <tr key={`${c.date}-${i}`} className="hover:bg-surface-container/20">
            <td className="px-3 py-2 text-on-surface">{t(`attendance.details.creditMode.${c.mode || 'leave'}`)}</td>
            <td className="px-3 py-2 text-center numeric font-semibold text-success">{c.minutes}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function MathLedger({
  late, early, overrun, effective, effectiveColor, effectiveLabel, t,
  // Legacy props kept so MonthlyDetails can keep calling without refactor.
  gap, credit,
}: {
  late: number
  early: number
  overrun?: number          // Phase 15: leave-overrun (mid-day late returns past tolerance)
  gap?: number              // legacy (monthly view): mid-day gap
  credit?: number           // legacy (monthly view): total credit subtracted
  effective: number
  effectiveColor: 'success' | 'warning' | 'error'
  effectiveLabel: string
  t: TFn
}) {
  const isV15 = overrun !== undefined
  const raw = isV15 ? late + early + (overrun ?? 0) : late + early + (gap ?? 0)
  return (
    <div className="bg-white rounded-md border border-outline-variant/30 p-3 text-label-md">
      <CalcRow label={t('attendance.details.calc.late')} value={late} hint={t('attendance.details.hint.late')} t={t} />
      <CalcRow label={t('attendance.details.calc.early')} value={early} hint={t('attendance.details.hint.early')} t={t} />
      {isV15 ? (
        <CalcRow label={t('attendance.details.calc.overrun')} value={overrun ?? 0} hint={t('attendance.details.hint.overrun')} t={t} />
      ) : (
        <CalcRow label={t('attendance.details.calc.gap')} value={gap ?? 0} hint={t('attendance.details.hint.gap')} t={t} />
      )}
      <div className="border-t border-outline-variant/30 my-2" />
      {isV15 ? (
        <CalcRow label={effectiveLabel} value={effective} bold color={effectiveColor} t={t} />
      ) : (
        <>
          <CalcRow label={t('attendance.details.calc.raw')} value={raw} bold t={t} />
          <CalcRow label={t('attendance.details.calc.credit')} value={-(credit ?? 0)} hint={t('attendance.details.hint.credit')} t={t} />
          <div className="border-t border-outline-variant/30 my-2" />
          <CalcRow label={effectiveLabel} value={effective} bold color={effectiveColor} t={t} />
        </>
      )}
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
  const sign = value < 0 ? '−' : ''
  const abs = Math.abs(value)
  return (
    <div className="flex items-baseline justify-between gap-3 py-0.5">
      <div className="flex-1 min-w-0">
        <span className={`${bold ? 'font-semibold' : ''} ${colorCls}`}>{label}</span>
        {hint && <span className="ms-2 text-label-sm text-on-surface-variant">{hint}</span>}
      </div>
      <span className={`numeric ${bold ? 'font-bold' : 'font-semibold'} ${colorCls} whitespace-nowrap`}>
        {sign}{abs} {t('attendance.adj.minutes')}
      </span>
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
