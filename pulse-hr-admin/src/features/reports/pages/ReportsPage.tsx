import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import {
  BarChart, Bar, PieChart, Pie, Cell, LineChart, Line, XAxis, YAxis, Tooltip,
  ResponsiveContainer, CartesianGrid, Legend,
} from 'recharts'
import { reportsService } from '../../../services/reports'
import { leavesService } from '../../../services/leaves'

const PIE_COLORS = ['#1a237e', '#1b6d24', '#4555b7', '#767683']

export function ReportsPage() {
  const { t } = useTranslation()

  const REPORTS = [
    { key: 'payrollSummary', icon: 'payments', color: 'bg-primary-container/10 text-primary-container', title: t('reports.payrollSummary'), desc: t('reports.descriptions.payrollSummary') },
    { key: 'sscReport', icon: 'account_balance', color: 'bg-success-container text-success', title: t('reports.sscReport'), desc: t('reports.descriptions.sscReport') },
    { key: 'headcount', icon: 'groups', color: 'bg-secondary-container text-secondary', title: t('reports.headcount'), desc: t('reports.descriptions.headcount') },
    { key: 'leaveReport', icon: 'event_note', color: 'bg-warning-container text-warning', title: t('reports.leaveReport'), desc: t('reports.descriptions.leaveReport') },
  ]
  const [active, setActive] = useState<string | null>(null)

  const { data: headcount } = useQuery({
    queryKey: ['reports', 'headcount'],
    queryFn: reportsService.headcount,
  })

  const { data: payrollSummary } = useQuery({
    queryKey: ['reports', 'payroll-summary'],
    queryFn: () => reportsService.payrollSummary(),
  })

  const { data: leaveSummary } = useQuery({
    queryKey: ['reports', 'leave-summary'],
    queryFn: () => reportsService.leaveSummary(),
  })

  const deptData = headcount?.byDepartment.map((d) => ({ dept: d.deptName, count: d.count })) ?? []

  const payrollMonthly = (payrollSummary?.months ?? []).map((m) => ({
    month: new Date(m.year, m.month - 1).toLocaleString('en', { month: 'short' }),
    gross: Math.round(m.totalGross / 1000 * 10) / 10,
    net: Math.round(m.totalNet / 1000 * 10) / 10,
  }))

  const leaveData = (leaveSummary?.summary ?? []).map((s, i) => ({
    name: s.typeName,
    value: s.totalDays,
    fill: PIE_COLORS[i % PIE_COLORS.length],
  }))

  return (
    <div className="space-y-6">
      <PageHeader title={t('reports.title')} subtitle={t('reports.subtitle')} />

      {/* Report cards */}
      <div className="grid sm:grid-cols-2 lg:grid-cols-4 gap-4">
        {REPORTS.map((r) => (
          <button
            key={r.key}
            onClick={() => setActive(active === r.key ? null : r.key)}
            className={`bg-white rounded-xl shadow-level-1 border p-5 text-start hover:shadow-level-2 transition-all ${
              active === r.key
                ? 'border-primary-container ring-2 ring-primary-container/20'
                : 'border-outline-variant/30'
            }`}
          >
            <div className={`w-10 h-10 rounded-xl flex items-center justify-center mb-3 ${r.color}`}>
              <span className="material-symbols-outlined">{r.icon}</span>
            </div>
            <p className="font-semibold text-on-surface text-body-sm">{r.title}</p>
            <p className="text-xs text-on-surface-variant mt-1">{r.desc}</p>
            <div className="flex items-center gap-2 mt-3">
              <span className="badge badge-primary text-xs gap-1">
                <span className="material-symbols-outlined text-sm">download</span>
                {t('reports.download')}
              </span>
            </div>
          </button>
        ))}
      </div>

      {/* Visualizations */}
      <div className="grid lg:grid-cols-2 gap-4">
        {/* Payroll trend */}
        <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-6">
          <h2 className="text-h3 text-on-surface mb-1">{t('reports.charts.payrollTrend', { year: payrollSummary?.year ?? '' })}</h2>
          <p className="text-body-sm text-on-surface-variant mb-4">{t('reports.charts.payrollTrendSubtitle')}</p>
          {payrollMonthly.length > 0 ? (
            <ResponsiveContainer width="100%" height={220}>
              <LineChart data={payrollMonthly}>
                <CartesianGrid strokeDasharray="3 3" stroke="#e4e1ec" />
                <XAxis dataKey="month" tick={{ fontSize: 11, fill: '#767683' }} axisLine={false} tickLine={false} />
                <YAxis tick={{ fontSize: 11, fill: '#767683' }} axisLine={false} tickLine={false} tickFormatter={(v) => `${v}K`} />
                <Tooltip contentStyle={{ border: '1px solid #e4e1ec', borderRadius: 8, fontSize: 12 }} formatter={(v) => [`${v}K JOD`]} />
                <Legend wrapperStyle={{ fontSize: 12 }} />
                <Line type="monotone" dataKey="gross" stroke="#1a237e" strokeWidth={2} dot={false} name={t('reports.charts.gross')} />
                <Line type="monotone" dataKey="net" stroke="#1b6d24" strokeWidth={2} dot={false} name={t('reports.charts.net')} strokeDasharray="5 3" />
              </LineChart>
            </ResponsiveContainer>
          ) : (
            <div className="h-[220px] flex items-center justify-center text-on-surface-variant text-body-sm">
              {t('reports.noPayrollData')}
            </div>
          )}
        </div>

        {/* Leave distribution */}
        <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-6">
          <h2 className="text-h3 text-on-surface mb-1">{t('reports.charts.leaveDistribution', { year: leaveSummary?.year ?? '' })}</h2>
          <p className="text-body-sm text-on-surface-variant mb-4">{t('reports.charts.leaveDistributionSubtitle')}</p>
          {leaveData.length > 0 ? (
            <div className="flex items-center gap-6">
              <ResponsiveContainer width="50%" height={200}>
                <PieChart>
                  <Pie data={leaveData} cx="50%" cy="50%" innerRadius={50} outerRadius={80} paddingAngle={3} dataKey="value">
                    {leaveData.map((entry, i) => <Cell key={i} fill={entry.fill} />)}
                  </Pie>
                  <Tooltip contentStyle={{ border: '1px solid #e4e1ec', borderRadius: 8, fontSize: 12 }} />
                </PieChart>
              </ResponsiveContainer>
              <div className="space-y-2 flex-1">
                {leaveData.map((d) => (
                  <div key={d.name} className="flex items-center justify-between text-body-sm">
                    <div className="flex items-center gap-2">
                      <div className="w-3 h-3 rounded-full" style={{ background: d.fill }} />
                      <span className="text-on-surface-variant">{d.name}</span>
                    </div>
                    <span className="numeric font-medium text-on-surface">{d.value} {t('common.days')}</span>
                  </div>
                ))}
              </div>
            </div>
          ) : (
            <div className="h-[200px] flex items-center justify-center text-on-surface-variant text-body-sm">
              {t('reports.noLeaveData')}
            </div>
          )}
        </div>

        {/* Department headcount */}
        <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-6 lg:col-span-2">
          <h2 className="text-h3 text-on-surface mb-1">{t('reports.charts.headcountByDept')}</h2>
          <p className="text-body-sm text-on-surface-variant mb-4">{t('reports.charts.headcountTotal', { total: headcount?.total ?? '—' })}</p>
          {deptData.length > 0 ? (
            <ResponsiveContainer width="100%" height={220}>
              <BarChart data={deptData} barSize={30}>
                <CartesianGrid strokeDasharray="3 3" stroke="#e4e1ec" />
                <XAxis dataKey="dept" tick={{ fontSize: 11, fill: '#767683' }} axisLine={false} tickLine={false} />
                <YAxis tick={{ fontSize: 11, fill: '#767683' }} axisLine={false} tickLine={false} />
                <Tooltip contentStyle={{ border: '1px solid #e4e1ec', borderRadius: 8, fontSize: 12 }} />
                <Legend wrapperStyle={{ fontSize: 12 }} />
                <Bar dataKey="count" fill="#1a237e" radius={[4, 4, 0, 0]} name={t('reports.charts.headcount')} />
              </BarChart>
            </ResponsiveContainer>
          ) : (
            <div className="h-[220px] flex items-center justify-center text-on-surface-variant text-body-sm">
              {t('reports.noHeadcountData')}
            </div>
          )}
        </div>
      </div>
    </div>
  )
}
