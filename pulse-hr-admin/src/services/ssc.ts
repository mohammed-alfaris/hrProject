import { api } from '../lib/api'

export interface SscSettings {
  id: string; effectiveYear: number; employeeRate: number; employerRate: number; monthlyCapJod: number; isActive: boolean
}

export interface SscReportEntry {
  employeeId: string; employeeName: string
  grossSalary: number; sscBase: number
  sscEmployeeShare: number; sscEmployerShare: number
  totalSsc: number; sscCapApplied: boolean
}

export interface SscReport {
  year: number; month: number
  totalEmployeeShare: number; totalEmployerShare: number; totalSsc: number
  cappedEmployeeCount: number
  entries: SscReportEntry[]
}

export const sscService = {
  getSettings: () =>
    api.get<SscSettings[]>('/ssc/settings').then(r => r.data),

  updateSettings: (id: string, data: { employeeRate: number; employerRate: number; monthlyCapJod: number }) =>
    api.put(`/ssc/settings/${id}`, data),

  getReport: (year: number, month: number) =>
    api.get<SscReport>(`/ssc/report/${year}/${month}`).then(r => r.data),
}
