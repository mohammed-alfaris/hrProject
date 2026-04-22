import { api } from '../lib/api'

export interface HeadcountReport {
  total: number; onLeave: number
  byDepartment: { deptName: string; count: number }[]
}

export interface PayrollSummaryReport {
  year: number
  months: { month: number; year: number; status: string; totalGross: number; totalSscEmployee: number; totalSscEmployer: number; totalTax: number; totalNet: number }[]
}

export interface LeaveSummaryReport {
  year: number
  summary: { typeCode: string; typeName: string; totalRequests: number; totalDays: number }[]
}

export const reportsService = {
  headcount: () =>
    api.get<HeadcountReport>('/reports/headcount').then(r => r.data),

  payrollSummary: (year?: number) =>
    api.get<PayrollSummaryReport>('/reports/payroll-summary', { params: { year } }).then(r => r.data),

  leaveSummary: (year?: number) =>
    api.get<LeaveSummaryReport>('/reports/leave-summary', { params: { year } }).then(r => r.data),
}
