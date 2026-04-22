export interface SscSettings {
  id: string
  effectiveYear: number
  employeeRate: number
  employerRate: number
  monthlyCapJod: number
  isActive: boolean
}

export interface SscReportEntry {
  employeeId: string
  employeeCode: string
  employeeNameEn: string
  employeeNameAr: string
  sscNumber?: string
  grossSalary: number
  sscBase: number
  employeeShare: number
  employerShare: number
  totalContribution: number
  capApplied: boolean
}

export interface SscMonthlyReport {
  year: number
  month: number
  entries: SscReportEntry[]
  totalEmployeeShare: number
  totalEmployerShare: number
  totalContribution: number
  employeesAtCap: number
}

export interface TaxBracket {
  id: string
  effectiveYear: number
  lowerBound: number
  upperBound?: number
  rate: number
  sortOrder: number
}

export interface TaxExemption {
  id: string
  effectiveYear: number
  individualAmount: number
  familyAmount?: number
}
