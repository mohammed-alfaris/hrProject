import { api } from '../lib/api'

export interface PayrollRun {
  id: string; month: number; year: number; runDate: string
  status: string; totalGross: number; totalSscEmployee: number
  totalSscEmployer: number; totalTax: number; totalNet: number; entryCount: number
}

export interface PayrollEntry {
  id: string; employeeId: string; employeeName: string
  basicSalary: number; totalAllowances: number; totalBonuses: number; grossSalary: number
  sscBase: number; sscEmployeeShare: number; sscEmployerShare: number; sscCapApplied: boolean
  taxableIncome: number; incomeTaxMonthly: number; otherDeductions: number; netSalary: number
  status: string; bankAccount?: string
}

export const payrollService = {
  listRuns: (year?: number) =>
    api.get<{ total: number; page: number; pageSize: number; runs: PayrollRun[] }>(
      '/payroll/runs', { params: { year, pageSize: 200 } }
    ).then(r => r.data.runs ?? []),

  getRun: (id: string) =>
    api.get<PayrollRun>(`/payroll/runs/${id}`).then(r => r.data),

  getEntries: (runId: string) =>
    api.get<PayrollEntry[]>(`/payroll/runs/${runId}/entries`).then(r => r.data),

  createRun: (month: number, year: number) =>
    api.post<{ id: string; status: string; entryCount: number }>('/payroll/runs', { month, year }).then(r => r.data),

  approveRun: (id: string) =>
    api.put(`/payroll/runs/${id}/approve`),

  deleteRun: (id: string) =>
    api.delete(`/payroll/runs/${id}`),
}
