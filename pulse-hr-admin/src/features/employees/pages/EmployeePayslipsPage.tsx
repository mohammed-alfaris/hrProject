import { useState, useMemo } from 'react'
import { useParams, useNavigate } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useQuery } from '@tanstack/react-query'
import jsPDF from 'jspdf'
import autoTable from 'jspdf-autotable'
import { employeeService } from '../../../services/employees'
import type { PayslipEntry, PayslipHistoryResponse, ApiAdjustment } from '../../../services/employees'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { useUiStore } from '../../../store/uiStore'

function fmt(n: number) {
  return n.toLocaleString('en', { minimumFractionDigits: 3, maximumFractionDigits: 3 })
}

function monthLabel(year: number, month: number, lang: string) {
  return new Date(year, month - 1).toLocaleString(lang === 'ar' ? 'ar-JO' : 'en', {
    month: 'long', year: 'numeric',
  })
}

function toOrdinal(year: number, month: number) { return year * 100 + month }

function getAdjForMonth(adjustments: ApiAdjustment[], year: number, month: number) {
  const applicable = adjustments.filter(
    (a) => a.isRecurring || (a.applicableYear === year && a.applicableMonth === month),
  )
  const bonuses = applicable.filter((a) => a.type === 'Bonus').reduce((s, a) => s + a.amount, 0)
  const deductions = applicable.filter((a) => a.type === 'Deduction').reduce((s, a) => s + a.amount, 0)
  return { bonuses, deductions }
}

function SscFrozenBadge({ label }: { label: string }) {
  return (
    <span className="inline-flex items-center gap-1 bg-amber-100 text-amber-700 text-xs px-2 py-0.5 rounded-full font-medium">
      <span className="material-symbols-outlined text-sm">lock</span>
      {label}
    </span>
  )
}

// ─── CSV export ──────────────────────────────────────────────────────────────

function downloadCsv(rows: string[][], filename: string) {
  const csv = rows.map((r) => r.map((c) => `"${c}"`).join(',')).join('\n')
  const blob = new Blob(['\uFEFF' + csv], { type: 'text/csv;charset=utf-8;' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a'); a.href = url; a.download = filename; a.click()
  URL.revokeObjectURL(url)
}

function exportCsv(
  emp: PayslipHistoryResponse['employee'],
  payslips: PayslipEntry[],
  label: string,
  adjustments: ApiAdjustment[] = [],
) {
  const header = ['Employee', 'Code', 'Period', 'Gross (JOD)', 'Bonuses (JOD)', 'SSC Base (JOD)',
    'SSC Emp. (JOD)', 'SSC Emplr. (JOD)', 'Income Tax (JOD)', 'Deductions (JOD)', 'Net (JOD)']
  const rows = payslips.map((p) => {
    const { bonuses, deductions } = getAdjForMonth(adjustments, p.year, p.month)
    return [
      `${emp.firstNameEn} ${emp.lastNameEn}`, emp.employeeCode,
      `${String(p.month).padStart(2, '0')}/${p.year}`,
      p.grossSalary.toFixed(3), bonuses.toFixed(3), p.sscBase.toFixed(3),
      p.sscEmployeeShare.toFixed(3), p.sscEmployerShare.toFixed(3),
      p.incomeTax.toFixed(3), deductions.toFixed(3), p.netSalary.toFixed(3),
    ]
  })
  downloadCsv([header, ...rows], `payslips_${emp.employeeCode}_${label.replace(/\s/g, '_')}.csv`)
}

// ─── PDF generation ──────────────────────────────────────────────────────────

const PRIMARY = [26, 35, 126] as [number, number, number]   // #1a237e
const LIGHT   = [240, 242, 255] as [number, number, number]
const RED     = [198, 40, 40] as [number, number, number]
const GREEN   = [27, 109, 36] as [number, number, number]
const GREY    = [118, 118, 131] as [number, number, number]

function addPdfHeader(
  doc: jsPDF,
  emp: PayslipHistoryResponse['employee'],
  subtitle: string,
) {
  const w = doc.internal.pageSize.getWidth()

  // Top bar
  doc.setFillColor(...PRIMARY)
  doc.rect(0, 0, w, 18, 'F')
  doc.setTextColor(255, 255, 255)
  doc.setFontSize(13)
  doc.setFont('helvetica', 'bold')
  doc.text('PulseHr', 14, 12)
  doc.setFontSize(8)
  doc.setFont('helvetica', 'normal')
  doc.text('Jordan HR & Payroll', 14, 16.5)
  doc.setFontSize(10)
  doc.setFont('helvetica', 'bold')
  doc.text(subtitle, w - 14, 12, { align: 'right' })
  doc.setFontSize(8)
  doc.setFont('helvetica', 'normal')
  doc.text(`Generated: ${new Date().toLocaleDateString('en-GB')}`, w - 14, 16.5, { align: 'right' })

  // Employee info block
  doc.setFillColor(...LIGHT)
  doc.rect(0, 18, w, 22, 'F')
  doc.setTextColor(0, 0, 0)
  doc.setFontSize(11)
  doc.setFont('helvetica', 'bold')
  doc.text(`${emp.firstNameEn} ${emp.lastNameEn}`, 14, 26)
  doc.setFontSize(8)
  doc.setFont('helvetica', 'normal')
  doc.setTextColor(...GREY)
  const infoLine = [
    emp.employeeCode,
    `NID: ${emp.nationalId}`,
    emp.department ? emp.department.name : '',
    `Hired: ${emp.hireDate}`,
  ].filter(Boolean).join('   ·   ')
  doc.text(infoLine, 14, 32)
  doc.setTextColor(0, 0, 0)
}

/** Single-month detailed payslip PDF */
function exportSingleMonthPdf(
  emp: PayslipHistoryResponse['employee'],
  p: PayslipEntry,
  adjustments: ApiAdjustment[] = [],
) {
  const doc = new jsPDF({ unit: 'mm', format: 'a4' })
  const period = new Date(p.year, p.month - 1).toLocaleString('en', { month: 'long', year: 'numeric' })
  addPdfHeader(doc, emp, `Payslip — ${period}`)

  const { bonuses, deductions: adjDeductions } = getAdjForMonth(adjustments, p.year, p.month)

  let y = 46

  // ── Earnings ──
  doc.setFontSize(9)
  doc.setFont('helvetica', 'bold')
  doc.setTextColor(...PRIMARY)
  doc.text('EARNINGS', 14, y)
  y += 2

  const earningsBody: string[][] = [['Gross Salary', fmt(p.grossSalary)]]
  if (bonuses > 0) earningsBody.push([`Bonuses / Awards`, `+${fmt(bonuses)}`])

  autoTable(doc, {
    startY: y,
    margin: { left: 14, right: 14 },
    head: [['Description', 'Amount (JOD)']],
    body: earningsBody,
    headStyles: { fillColor: PRIMARY, fontSize: 8, textColor: 255 },
    bodyStyles: { fontSize: 9 },
    columnStyles: { 1: { halign: 'right' } },
    theme: 'striped',
  })
  y = (doc as any).lastAutoTable.finalY + 6

  // ── Deductions ──
  doc.setFont('helvetica', 'bold')
  doc.setTextColor(...PRIMARY)
  doc.text('DEDUCTIONS', 14, y)
  y += 2

  const deductionRows: (string | number)[][] = [
    [`SSC (7.5%) — Base: ${fmt(p.sscBase)} JOD${p.sscFrozen ? ' [Frozen]' : ''}`, `-${fmt(p.sscEmployeeShare)}`],
    ['SSC Employer (14.25%)', `-${fmt(p.sscEmployerShare)}`],
  ]
  if (p.incomeTax > 0) {
    deductionRows.push(['Income Tax', `-${fmt(p.incomeTax)}`])
  }
  if (adjDeductions > 0) {
    deductionRows.push(['Deductions / Penalties', `-${fmt(adjDeductions)}`])
  }

  autoTable(doc, {
    startY: y,
    margin: { left: 14, right: 14 },
    head: [['Description', 'Amount (JOD)']],
    body: deductionRows,
    headStyles: { fillColor: [198, 40, 40] as [number,number,number], fontSize: 8, textColor: 255 },
    bodyStyles: { fontSize: 9, textColor: [...RED] },
    columnStyles: { 1: { halign: 'right' } },
    theme: 'striped',
  })
  y = (doc as any).lastAutoTable.finalY + 8

  // ── Net salary highlight box ──
  const pw = doc.internal.pageSize.getWidth()
  doc.setFillColor(...PRIMARY)
  doc.roundedRect(14, y, pw - 28, 18, 3, 3, 'F')
  doc.setTextColor(255, 255, 255)
  doc.setFont('helvetica', 'bold')
  doc.setFontSize(10)
  doc.text('NET SALARY', 20, y + 7)
  doc.setFontSize(14)
  doc.text(`${fmt(p.netSalary)} JOD`, pw - 20, y + 10, { align: 'right' })
  y += 24

  // ── SSC freeze note ──
  if (p.sscFrozen) {
    doc.setFontSize(7.5)
    doc.setFont('helvetica', 'italic')
    doc.setTextColor(...GREY)
    doc.text(
      `* SSC base is frozen at ${fmt(p.sscBase)} JOD (declared salary). ` +
      `Gross exceeds the SSC base by ${fmt(p.grossSalary - p.sscBase)} JOD. ` +
      `SSC base will update at the start of ${p.year + 1}.`,
      14, y, { maxWidth: pw - 28 },
    )
    y += 10
  }

  // Partial month note
  if (p.isPartial) {
    doc.setFontSize(7.5)
    doc.setFont('helvetica', 'italic')
    doc.setTextColor(...GREY)
    doc.text(`* Hire month — ${p.daysWorked}/${p.daysInMonth} days worked (pro-rated).`, 14, y)
  }

  doc.save(`payslip_${emp.employeeCode}_${p.year}_${String(p.month).padStart(2, '0')}.pdf`)
}

/** Multi-month summary PDF */
function exportPeriodPdf(
  emp: PayslipHistoryResponse['employee'],
  payslips: PayslipEntry[],
  label: string,
  adjustments: ApiAdjustment[] = [],
) {
  const doc = new jsPDF({ unit: 'mm', format: 'a4', orientation: 'landscape' })
  addPdfHeader(doc, emp, `Payslip History — ${label}`)

  const totals = payslips.reduce(
    (acc, p) => {
      const { bonuses, deductions: adjDed } = getAdjForMonth(adjustments, p.year, p.month)
      return {
        gross: acc.gross + p.grossSalary,
        bonuses: acc.bonuses + bonuses,
        sscEmp: acc.sscEmp + p.sscEmployeeShare,
        sscEmr: acc.sscEmr + p.sscEmployerShare,
        tax: acc.tax + p.incomeTax,
        deductions: acc.deductions + adjDed,
        net: acc.net + p.netSalary,
      }
    },
    { gross: 0, bonuses: 0, sscEmp: 0, sscEmr: 0, tax: 0, deductions: 0, net: 0 },
  )

  const rows = payslips.map((p) => {
    const { bonuses, deductions: adjDed } = getAdjForMonth(adjustments, p.year, p.month)
    return [
      new Date(p.year, p.month - 1).toLocaleString('en', { month: 'long', year: 'numeric' })
        + (p.isPartial ? ` (${p.daysWorked}/${p.daysInMonth}d)` : '')
        + (p.sscFrozen ? ' 🔒' : ''),
      fmt(p.grossSalary),
      bonuses > 0 ? `+${fmt(bonuses)}` : '—',
      fmt(p.sscBase) + (p.sscFrozen ? ' *' : ''),
      `-${fmt(p.sscEmployeeShare)}`,
      `-${fmt(p.sscEmployerShare)}`,
      p.incomeTax > 0 ? `-${fmt(p.incomeTax)}` : '—',
      adjDed > 0 ? `-${fmt(adjDed)}` : '—',
      fmt(p.netSalary),
    ]
  })

  // Totals row
  rows.push([
    { content: 'TOTALS', styles: { fontStyle: 'bold' as const } },
    { content: fmt(totals.gross), styles: { fontStyle: 'bold' as const } },
    { content: totals.bonuses > 0 ? `+${fmt(totals.bonuses)}` : '—', styles: { fontStyle: 'bold' as const, textColor: GREEN } },
    '',
    { content: `-${fmt(totals.sscEmp)}`, styles: { fontStyle: 'bold' as const, textColor: RED } },
    { content: `-${fmt(totals.sscEmr)}`, styles: { fontStyle: 'bold' as const, textColor: [198, 100, 20] as [number,number,number] } },
    { content: totals.tax > 0 ? `-${fmt(totals.tax)}` : '—', styles: { fontStyle: 'bold' as const, textColor: RED } },
    { content: totals.deductions > 0 ? `-${fmt(totals.deductions)}` : '—', styles: { fontStyle: 'bold' as const, textColor: RED } },
    { content: fmt(totals.net), styles: { fontStyle: 'bold' as const, textColor: GREEN } },
  ] as any)

  autoTable(doc, {
    startY: 44,
    margin: { left: 14, right: 14 },
    head: [[
      'Period', 'Gross (JOD)', 'Bonuses (JOD)', 'SSC Base (JOD)',
      'SSC Emp. (JOD)', 'SSC Emplr. (JOD)', 'Tax (JOD)', 'Deductions (JOD)', 'Net (JOD)',
    ]],
    body: rows,
    headStyles: { fillColor: PRIMARY, fontSize: 8, textColor: 255 },
    bodyStyles: { fontSize: 8 },
    columnStyles: {
      0: { cellWidth: 40 },
      1: { halign: 'right' },
      2: { halign: 'right', textColor: GREEN },
      3: { halign: 'right' },
      4: { halign: 'right', textColor: RED },
      5: { halign: 'right', textColor: [198, 100, 20] as [number,number,number] },
      6: { halign: 'right', textColor: RED },
      7: { halign: 'right', textColor: RED },
      8: { halign: 'right', textColor: GREEN },
    },
    alternateRowStyles: { fillColor: [248, 249, 255] as [number,number,number] },
    rowPageBreak: 'avoid',
  })

  // SSC note
  if (payslips.some((p) => p.sscFrozen)) {
    const finalY = (doc as any).lastAutoTable.finalY + 5
    doc.setFontSize(7.5)
    doc.setFont('helvetica', 'italic')
    doc.setTextColor(...GREY)
    doc.text('* SSC base is frozen at the declared salary. Actual gross may exceed the SSC base during the year.', 14, finalY)
  }

  doc.save(`payslips_${emp.employeeCode}_${label.replace(/\s/g, '_')}.pdf`)
}

// ─── Component ───────────────────────────────────────────────────────────────

export function EmployeePayslipsPage() {
  const { id } = useParams<{ id: string }>()
  const navigate = useNavigate()
  const { t } = useTranslation()
  const { language } = useUiStore()

  const { data, isLoading, error } = useQuery({
    queryKey: ['payslip-history', id],
    queryFn: () => employeeService.getPayslipHistory(id!),
    enabled: !!id,
  })

  const { data: adjustments = [] } = useQuery({
    queryKey: ['adjustments', id],
    queryFn: () => employeeService.getAdjustments(id!),
    enabled: !!id,
  })

  const [fromYear, setFromYear] = useState<number | null>(null)
  const [fromMonth, setFromMonth] = useState<number | null>(null)
  const [toYear, setToYear] = useState<number | null>(null)
  const [toMonth, setToMonth] = useState<number | null>(null)

  const allPayslips = data?.payslips ?? []
  const employee = data?.employee

  const years = useMemo(
    () => [...new Set(allPayslips.map((p) => p.year))].sort((a, b) => a - b),
    [allPayslips],
  )

  const filtered = useMemo(() => {
    if (!fromYear && !toYear) return allPayslips
    return allPayslips.filter((p) => {
      const ord = toOrdinal(p.year, p.month)
      const lo = fromYear ? toOrdinal(fromYear, fromMonth ?? 1) : 0
      const hi = toYear ? toOrdinal(toYear, toMonth ?? 12) : Infinity
      return ord >= lo && ord <= hi
    })
  }, [allPayslips, fromYear, fromMonth, toYear, toMonth])

  const byYear = useMemo(
    () => filtered.reduce<Record<number, PayslipEntry[]>>((acc, p) => {
      ;(acc[p.year] ??= []).push(p)
      return acc
    }, {}),
    [filtered],
  )

  const totals = useMemo(
    () => filtered.reduce(
      (acc, p) => ({
        gross: acc.gross + p.grossSalary,
        sscEmp: acc.sscEmp + p.sscEmployeeShare,
        sscEmr: acc.sscEmr + p.sscEmployerShare,
        tax: acc.tax + p.incomeTax,
        net: acc.net + p.netSalary,
      }),
      { gross: 0, sscEmp: 0, sscEmr: 0, tax: 0, net: 0 },
    ),
    [filtered],
  )

  const frozenMonthCount = filtered.filter((p) => p.sscFrozen).length
  const firstFrozenPayslip = filtered.find((p) => p.sscFrozen)
  const MONTHS = Array.from({ length: 12 }, (_, i) => i + 1)

  const periodLabel = useMemo(() => {
    if (!fromYear && !toYear) return 'All'
    const from = fromYear ? new Date(fromYear, (fromMonth ?? 1) - 1).toLocaleString('en', { month: 'short', year: 'numeric' }) : ''
    const to   = toYear   ? new Date(toYear,   (toMonth   ?? 12) - 1).toLocaleString('en', { month: 'short', year: 'numeric' }) : ''
    return from && to ? `${from} – ${to}` : from || to
  }, [fromYear, fromMonth, toYear, toMonth])

  if (isLoading) return <div className="flex justify-center py-24"><LoadingSpinner /></div>

  if (error || !data) return (
    <div className="flex flex-col items-center py-24 gap-3 text-on-surface-variant">
      <span className="material-symbols-outlined text-4xl">error_outline</span>
      <p>{t('employees.payslips.loadError')}</p>
    </div>
  )

  return (
    <div className="space-y-6">
      {/* Back + header */}
      <div className="flex items-start gap-4">
        <button onClick={() => navigate(`/employees/${employee!.id}`)} className="btn-ghost p-1 mt-0.5">
          <span className="material-symbols-outlined text-xl">arrow_back</span>
        </button>
        <div className="flex-1">
          <h1 className="text-h1 text-on-surface">
            {employee!.firstNameEn} {employee!.lastNameEn} — {t('employees.payslips.title')}
          </h1>
          <p className="text-body-sm text-on-surface-variant mt-0.5">
            {employee!.employeeCode} · {employee!.hireDate} · {employee!.nationalId}
            {employee!.department && ` · ${employee!.department.name}`}
          </p>
        </div>
      </div>

      {/* ── Period filter + export ── */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-4 flex flex-wrap items-end gap-3">
        <div className="flex flex-col gap-1">
          <label className="text-label-sm text-on-surface-variant uppercase tracking-wider">{t('common.from')}</label>
          <div className="flex gap-2">
            <select value={fromMonth ?? ''} onChange={(e) => setFromMonth(e.target.value ? +e.target.value : null)} className="input-field w-auto">
              <option value="">{t('common.month')}</option>
              {MONTHS.map((m) => (
                <option key={m} value={m}>
                  {new Date(2000, m - 1).toLocaleString(language === 'ar' ? 'ar-JO' : 'en', { month: 'long' })}
                </option>
              ))}
            </select>
            <select value={fromYear ?? ''} onChange={(e) => setFromYear(e.target.value ? +e.target.value : null)} className="input-field w-auto">
              <option value="">{t('common.year')}</option>
              {years.map((y) => <option key={y} value={y}>{y}</option>)}
            </select>
          </div>
        </div>

        <div className="flex flex-col gap-1">
          <label className="text-label-sm text-on-surface-variant uppercase tracking-wider">{t('common.to')}</label>
          <div className="flex gap-2">
            <select value={toMonth ?? ''} onChange={(e) => setToMonth(e.target.value ? +e.target.value : null)} className="input-field w-auto">
              <option value="">{t('common.month')}</option>
              {MONTHS.map((m) => (
                <option key={m} value={m}>
                  {new Date(2000, m - 1).toLocaleString(language === 'ar' ? 'ar-JO' : 'en', { month: 'long' })}
                </option>
              ))}
            </select>
            <select value={toYear ?? ''} onChange={(e) => setToYear(e.target.value ? +e.target.value : null)} className="input-field w-auto">
              <option value="">{t('common.year')}</option>
              {years.map((y) => <option key={y} value={y}>{y}</option>)}
            </select>
          </div>
        </div>

        {(fromYear || toYear) && (
          <button className="btn-ghost self-end" onClick={() => { setFromYear(null); setFromMonth(null); setToYear(null); setToMonth(null) }}>
            <span className="material-symbols-outlined text-base">close</span>
          </button>
        )}

        <div className="flex-1" />

        <div className="flex gap-2 self-end">
          <button
            className="btn-secondary"
            onClick={() => employee && exportCsv(employee, filtered, periodLabel, adjustments)}
            disabled={filtered.length === 0}
            title="Export CSV"
          >
            <span className="material-symbols-outlined text-base">table_view</span>
            CSV
            {filtered.length > 0 && <span className="ms-1 text-on-surface-variant text-xs">({filtered.length})</span>}
          </button>
          <button
            className="btn-primary"
            onClick={() => employee && exportPeriodPdf(employee, filtered, periodLabel, adjustments)}
            disabled={filtered.length === 0}
            title="Export PDF"
          >
            <span className="material-symbols-outlined text-base">picture_as_pdf</span>
            PDF
            {filtered.length > 0 && <span className="ms-1 text-white/70 text-xs">({filtered.length})</span>}
          </button>
        </div>
      </div>

      {/* SSC freeze banner */}
      {frozenMonthCount > 0 && firstFrozenPayslip && (
        <div className="bg-amber-50 border border-amber-200 rounded-xl px-5 py-4 flex items-start gap-3">
          <span className="material-symbols-outlined text-amber-600 mt-0.5">info</span>
          <div className="text-body-sm">
            <p className="font-semibold text-on-surface mb-1">{t('employees.payslips.sscRuleTitle')}</p>
            <p className="text-on-surface-variant">
              <SscFrozenBadge label={t('employees.payslips.sscFrozenBadge')} />{' '}
              {t('employees.payslips.sscFrozenNote', { amount: fmt(firstFrozenPayslip.sscBase) })}
            </p>
          </div>
        </div>
      )}

      {/* KPI strip */}
      <div className="grid grid-cols-2 lg:grid-cols-5 gap-3">
        {[
          { label: t('employees.payslips.kpi.totalGross'), value: fmt(totals.gross), cls: '' },
          { label: t('employees.payslips.kpi.sscEmployee'), value: fmt(totals.sscEmp), cls: 'text-warning' },
          { label: t('employees.payslips.kpi.sscEmployer'), value: fmt(totals.sscEmr), cls: 'text-orange-600' },
          { label: t('employees.payslips.kpi.incomeTax'), value: fmt(totals.tax), cls: 'text-error' },
          { label: t('employees.payslips.kpi.totalNet'), value: fmt(totals.net), cls: 'text-success' },
        ].map((k) => (
          <div key={k.label} className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-4">
            <p className="text-xs text-on-surface-variant mb-1">{k.label}</p>
            <p className={`text-label-md font-bold numeric ${k.cls || 'text-on-surface'}`}>
              {k.value} <span className="text-xs font-normal text-on-surface-variant">{t('common.jod')}</span>
            </p>
          </div>
        ))}
      </div>

      {/* Per-year tables */}
      {filtered.length === 0 ? (
        <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 py-16 flex flex-col items-center gap-3 text-on-surface-variant">
          <span className="material-symbols-outlined text-4xl">receipt_long</span>
          <p className="text-body-sm">{t('common.noResults')}</p>
        </div>
      ) : (
        Object.entries(byYear).sort(([a], [b]) => +a - +b).map(([year, months]) => {
          const yrTotals = months.reduce(
            (acc, p) => ({
              gross: acc.gross + p.grossSalary,
              sscEmp: acc.sscEmp + p.sscEmployeeShare,
              sscEmr: acc.sscEmr + p.sscEmployerShare,
              tax: acc.tax + p.incomeTax,
              net: acc.net + p.netSalary,
            }),
            { gross: 0, sscEmp: 0, sscEmr: 0, tax: 0, net: 0 },
          )
          const hasFrozen = months.some((m) => m.sscFrozen)
          const frozenSscBase = months.find((m) => m.sscFrozen)?.sscBase ?? 0

          return (
            <div key={year} className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 overflow-hidden">
              {/* Year header */}
              <div className="flex items-center justify-between px-6 py-3 bg-primary-container/5 border-b border-outline-variant/20">
                <div className="flex items-center gap-3">
                  <span className="text-h3 text-on-surface font-bold">{year}</span>
                  <span className="text-body-sm text-on-surface-variant">{months.length} {t('employees.payslips.payslips')}</span>
                  {hasFrozen && (
                    <span className="text-xs text-amber-700 bg-amber-100 px-2 py-0.5 rounded-full">
                      {t('employees.payslips.sscFrozenNote', { amount: fmt(frozenSscBase) })}
                    </span>
                  )}
                </div>
                <div className="flex items-center gap-4">
                  <div className="text-body-sm text-on-surface-variant hidden md:flex gap-4">
                    <span>{t('common.gross')}: <strong className="numeric text-on-surface">{fmt(yrTotals.gross)}</strong></span>
                    <span>{t('common.net')}: <strong className="numeric text-success">{fmt(yrTotals.net)}</strong></span>
                  </div>
                  <div className="flex gap-1">
                    <button
                      className="btn-ghost text-xs gap-1 px-2 py-1"
                      onClick={() => employee && exportCsv(employee, months, String(year), adjustments)}
                      title={`CSV ${year}`}
                    >
                      <span className="material-symbols-outlined text-base">table_view</span>
                      CSV
                    </button>
                    <button
                      className="btn-ghost text-xs gap-1 px-2 py-1 text-error"
                      onClick={() => employee && exportPeriodPdf(employee, months, String(year), adjustments)}
                      title={`PDF ${year}`}
                    >
                      <span className="material-symbols-outlined text-base">picture_as_pdf</span>
                      PDF
                    </button>
                  </div>
                </div>
              </div>

              <div className="overflow-x-auto">
                <table className="w-full text-body-sm">
                  <thead>
                    <tr className="bg-surface-container-low border-b border-outline-variant/20">
                      <th className="text-start ps-6 py-2.5 text-label-sm text-on-surface-variant uppercase tracking-wider">{t('employees.payslips.columns.period')}</th>
                      <th className="text-end px-4 py-2.5 text-label-sm text-on-surface-variant uppercase tracking-wider">{t('employees.payslips.columns.gross')}</th>
                      <th className="text-end px-4 py-2.5 text-label-sm text-on-surface-variant uppercase tracking-wider">
                        {t('employees.payslips.columns.sscBase')}
                        <span className="text-xs font-normal ms-1 opacity-60">({t('employees.payslips.columns.declared')})</span>
                      </th>
                      <th className="text-end px-4 py-2.5 text-label-sm text-on-surface-variant uppercase tracking-wider">{t('employees.payslips.columns.sscEmp')}</th>
                      <th className="text-end px-4 py-2.5 text-label-sm text-on-surface-variant uppercase tracking-wider">{t('employees.payslips.columns.sscEmplr')}</th>
                      <th className="text-end px-4 py-2.5 text-label-sm text-on-surface-variant uppercase tracking-wider">{t('employees.payslips.columns.tax')}</th>
                      <th className="text-end pe-4 py-2.5 text-label-sm text-on-surface-variant uppercase tracking-wider">{t('employees.payslips.columns.net')}</th>
                      <th className="py-2.5 px-2 w-10" />
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-outline-variant/15">
                    {months.map((p) => (
                      <tr key={`${p.year}-${p.month}`} className={`transition-colors hover:bg-surface-container/40 ${p.sscFrozen ? 'bg-amber-50/60' : ''}`}>
                        <td className="ps-6 py-3.5">
                          <p className="font-medium text-on-surface">{monthLabel(p.year, p.month, language)}</p>
                          {p.isPartial && <p className="text-xs text-on-surface-variant">{t('employees.payslips.partialMonth', { worked: p.daysWorked, total: p.daysInMonth })}</p>}
                          {p.sscFrozen && <SscFrozenBadge label={t('employees.payslips.sscFrozenBadge')} />}
                        </td>
                        <td className="px-4 py-3.5 text-end">
                          <span className="numeric font-medium text-on-surface">{fmt(p.grossSalary)}</span>
                          {p.sscFrozen && <p className="text-xs text-amber-600 text-end">+{fmt(p.grossSalary - p.declaredSscSalary)} {t('employees.payslips.aboveSscBase')}</p>}
                        </td>
                        <td className="px-4 py-3.5 text-end">
                          <span className={`numeric ${p.sscFrozen ? 'text-amber-700 font-medium' : 'text-on-surface'}`}>{fmt(p.sscBase)}</span>
                        </td>
                        <td className="px-4 py-3.5 text-end numeric text-error">-{fmt(p.sscEmployeeShare)}</td>
                        <td className="px-4 py-3.5 text-end numeric text-orange-600">-{fmt(p.sscEmployerShare)}</td>
                        <td className="px-4 py-3.5 text-end numeric text-error">
                          {p.incomeTax > 0 ? `-${fmt(p.incomeTax)}` : <span className="text-on-surface-variant text-xs">—</span>}
                        </td>
                        <td className="pe-4 py-3.5 text-end">
                          <span className="numeric font-bold text-success">{fmt(p.netSalary)}</span>
                        </td>
                        {/* Per-row export */}
                        <td className="px-2 py-3.5 text-center">
                          <div className="flex gap-0.5 justify-center">
                            <button
                              onClick={() => employee && exportCsv(employee, [p], `${p.year}_${String(p.month).padStart(2,'0')}`, adjustments)}
                              className="btn-ghost p-1 text-on-surface-variant hover:text-primary-container"
                              title="CSV"
                            >
                              <span className="material-symbols-outlined text-base">table_view</span>
                            </button>
                            <button
                              onClick={() => employee && exportSingleMonthPdf(employee, p, adjustments)}
                              className="btn-ghost p-1 text-on-surface-variant hover:text-error"
                              title="PDF"
                            >
                              <span className="material-symbols-outlined text-base">picture_as_pdf</span>
                            </button>
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                  <tfoot>
                    <tr className="border-t-2 border-outline-variant/30 bg-surface-container-low font-semibold text-body-sm">
                      <td className="ps-6 py-3 text-on-surface">{t('employees.payslips.yearTotals', { year })}</td>
                      <td className="px-4 py-3 text-end numeric text-on-surface">{fmt(yrTotals.gross)}</td>
                      <td className="px-4 py-3" />
                      <td className="px-4 py-3 text-end numeric text-error">-{fmt(yrTotals.sscEmp)}</td>
                      <td className="px-4 py-3 text-end numeric text-orange-600">-{fmt(yrTotals.sscEmr)}</td>
                      <td className="px-4 py-3 text-end numeric text-error">{yrTotals.tax > 0 ? `-${fmt(yrTotals.tax)}` : '—'}</td>
                      <td className="pe-4 py-3 text-end numeric text-success">{fmt(yrTotals.net)}</td>
                      <td />
                    </tr>
                  </tfoot>
                </table>
              </div>
            </div>
          )
        })
      )}
    </div>
  )
}
