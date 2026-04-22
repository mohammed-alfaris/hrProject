export type PayrollRunStatus = 'Draft' | 'UnderReview' | 'Approved' | 'Paid'
export type PayrollEntryStatus = 'Calculated' | 'PendingReview' | 'Error'

export interface PayrollRun {
  id: string
  month: number
  year: number
  runDate: string
  status: PayrollRunStatus
  totalGross: number
  totalSscEmployee: number
  totalSscEmployer: number
  totalTax: number
  totalNet: number
  employeeCount: number
  approvedBy?: string
  approvedAt?: string
}

export interface PayrollEntry {
  id: string
  employeeId: string
  employeeCode: string
  employeeNameEn: string
  employeeNameAr: string
  photoUrl?: string
  departmentName?: string
  basicSalary: number
  totalAllowances: number
  grossSalary: number
  sscBase: number
  sscEmployeeShare: number
  sscEmployerShare: number
  taxableIncome: number
  incomeTaxMonthly: number
  otherDeductions: number
  netSalary: number
  sscCapApplied: boolean
  status: PayrollEntryStatus
}

export interface RunPayrollDto {
  month: number
  year: number
}
