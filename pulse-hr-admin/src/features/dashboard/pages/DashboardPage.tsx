import { useTranslation } from 'react-i18next'
import { useQuery } from '@tanstack/react-query'
import { KpiCard } from '../../../components/ui/KpiCard'
import { reportsService } from '../../../services/reports'
import { leavesService } from '../../../services/leaves'
import {
  BarChart, Bar, LineChart, Line, XAxis, YAxis, Tooltip, ResponsiveContainer, CartesianGrid,
} from 'recharts'

export function DashboardPage() {
  const { t, i18n } = useTranslation()

  const { data: headcount } = useQuery({
    queryKey: ['reports', 'headcount'],
    queryFn: reportsService.headcount,
  })

  const { data: payrollSummary } = useQuery({
    queryKey: ['reports', 'payroll-summary'],
    queryFn: () => reportsService.payrollSummary(),
  })

  const { data: pendingLeaves } = useQuery({
    queryKey: ['leaves', 'pending-count'],
    queryFn: () => leavesService.listRequests({ status: 'Pending', pageSize: 1 }),
  })

  const deptData = headcount?.byDepartment.map((d) => ({ dept: d.deptName, count: d.count })) ?? []

  const payrollTrend = (payrollSummary?.months ?? []).map((m) => ({
    month: new Date(m.year, m.month - 1).toLocaleString('en', { month: 'short' }),
    amount: Math.round(m.totalGross / 1000 * 10) / 10,
  }))

  const latestPayroll = payrollSummary?.months?.at(-1)

  return (
    <div className="space-y-6">
      <div className="flex items-start justify-between gap-4 flex-wrap">
        <div>
          <h1 className="text-h1 text-on-surface">{t('dashboard.title')}</h1>
          <p className="text-body-sm text-on-surface-variant mt-0.5">
            {new Date().toLocaleDateString(i18n.language, { weekday: 'long', year: 'numeric', month: 'long', day: 'numeric' })}
          </p>
        </div>
        <button className="btn-secondary">
          <span className="material-symbols-outlined text-base">download</span>
          {t('dashboard.export')}
        </button>
      </div>

      {/* KPI Grid */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-4">
        <KpiCard
          icon="groups"
          title={t('dashboard.totalEmployees')}
          value={headcount?.total?.toString() ?? '—'}
          subtitle={headcount ? t('dashboard.onLeaveCount', { count: headcount.onLeave }) : ''}
          subtitleVariant={headcount?.onLeave ? 'warning' : 'default'}
          action={<span className="badge badge-success">{t('dashboard.active')}</span>}
        />
        <KpiCard
          icon="person_check"
          title={t('dashboard.attendanceRate')}
          value="—"
          subtitle={t('dashboard.attendanceRealtime')}
          subtitleVariant="default"
        />
        <KpiCard
          icon="event_busy"
          iconBg="bg-error/10"
          iconColor="text-error"
          title={t('dashboard.pendingLeaves')}
          value={pendingLeaves?.total?.toString() ?? '—'}
          subtitle={pendingLeaves?.total ? t('dashboard.requiresAttention') + ' ⚠' : t('dashboard.noPendingRequests')}
          subtitleVariant={pendingLeaves?.total ? 'error' : 'default'}
          action={
            <span className="text-primary-container text-xs cursor-pointer hover:underline">
              {t('dashboard.reviewAll')}
            </span>
          }
        />
        <KpiCard
          icon="payments"
          title={t('dashboard.estMonthlyPayroll')}
          value={latestPayroll ? `${(latestPayroll.totalGross / 1000).toFixed(1)}K` : '—'}
          subtitle={latestPayroll ? `${t('common.jod')} · ${new Date(latestPayroll.year, latestPayroll.month - 1).toLocaleString(i18n.language, { month: 'short', year: 'numeric' })}` : t('common.jod')}
          highlight
        />
      </div>

      {/* Charts row */}
      <div className="grid lg:grid-cols-2 gap-4">
        {/* Headcount by department */}
        <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-6">
          <h2 className="text-h3 text-on-surface mb-4">{t('dashboard.headcountByDept')}</h2>
          {deptData.length > 0 ? (
            <ResponsiveContainer width="100%" height={200}>
              <BarChart data={deptData} barSize={28}>
                <CartesianGrid strokeDasharray="3 3" stroke="#e4e1ec" />
                <XAxis dataKey="dept" tick={{ fontSize: 12, fill: '#767683' }} axisLine={false} tickLine={false} />
                <YAxis tick={{ fontSize: 12, fill: '#767683' }} axisLine={false} tickLine={false} />
                <Tooltip
                  contentStyle={{ border: '1px solid #e4e1ec', borderRadius: 8, fontSize: 13 }}
                  cursor={{ fill: '#f0eef8' }}
                />
                <Bar dataKey="count" fill="#1a237e" radius={[4, 4, 0, 0]} />
              </BarChart>
            </ResponsiveContainer>
          ) : (
            <div className="h-[200px] flex items-center justify-center text-on-surface-variant text-body-sm">
              {t('dashboard.noDepartmentData')}
            </div>
          )}
        </div>

        {/* Payroll trend */}
        <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-6">
          <h2 className="text-h3 text-on-surface mb-1">{t('dashboard.payrollTrend')}</h2>
          <p className="text-body-sm text-on-surface-variant mb-4">{t('dashboard.payrollSubtitle')}</p>
          {payrollTrend.length > 0 ? (
            <ResponsiveContainer width="100%" height={200}>
              <LineChart data={payrollTrend}>
                <CartesianGrid strokeDasharray="3 3" stroke="#e4e1ec" />
                <XAxis dataKey="month" tick={{ fontSize: 12, fill: '#767683' }} axisLine={false} tickLine={false} />
                <YAxis
                  tick={{ fontSize: 12, fill: '#767683' }} axisLine={false} tickLine={false}
                  tickFormatter={(v) => `${v}K`}
                />
                <Tooltip
                  contentStyle={{ border: '1px solid #e4e1ec', borderRadius: 8, fontSize: 13 }}
                  formatter={(v) => [`${v}K JOD`, 'Payroll']}
                />
                <Line
                  type="monotone" dataKey="amount" stroke="#1a237e" strokeWidth={2}
                  dot={{ fill: '#1a237e', r: 4 }} activeDot={{ r: 6 }}
                />
              </LineChart>
            </ResponsiveContainer>
          ) : (
            <div className="h-[200px] flex items-center justify-center text-on-surface-variant text-body-sm">
              {t('dashboard.noPayrollData')}
            </div>
          )}
        </div>
      </div>
    </div>
  )
}
