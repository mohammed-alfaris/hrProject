// employees service
import { api } from '../lib/api'

export interface ApiEmployee {
  id: string
  employeeCode: string
  firstNameAr: string; lastNameAr: string
  firstNameEn: string; lastNameEn: string
  displayName: string
  nationalId: string
  sscNumber?: string
  birthDate?: string
  gender?: string
  maritalStatus?: string
  phone?: string
  email?: string
  photoUrl?: string
  hireDate: string
  status: string
  isSscExempt: boolean
  department?: { id: string; name: string }
  jobTitle?: { id: string; name: string }
  branch?: { id: string; name: string }
  contracts?: ApiContract[]
  salaryStructures?: ApiSalaryStructure[]
}

export interface ApiContract {
  id: string; type: string; startDate: string; endDate?: string; probationEnd?: string; isActive: boolean
}

export interface ApiSalaryStructure {
  id: string; basicSalary: number; effectiveFrom: string; isCurrent: boolean
  allowances: { id: string; type: string; nameAr: string; nameEn: string; amount: number; isSscSubject: boolean; isTaxSubject: boolean }[]
}

export interface ApiDepartment { id: string; name: string; nameAr: string; nameEn: string; jobTitles: { id: string; name: string; nameAr: string; nameEn: string }[] }
export interface ApiBranch { id: string; name: string; nameAr: string; nameEn: string; latitude: number; longitude: number; radiusMeters: number }

export interface EmployeeListResponse {
  total: number; page: number; pageSize: number
  items: ApiEmployee[]
}

export const employeeService = {
  list: (params?: { q?: string; departmentId?: string; status?: string; page?: number; pageSize?: number }) =>
    api.get<EmployeeListResponse>('/employees', { params }).then(r => r.data),

  get: (id: string) =>
    api.get<ApiEmployee>(`/employees/${id}`).then(r => r.data),

  create: (data: object) =>
    api.post<{ id: string }>('/employees', data).then(r => r.data),

  update: (id: string, data: object) =>
    api.put(`/employees/${id}`, data),

  addContract: (id: string, data: object) =>
    api.post(`/employees/${id}/contracts`, data),

  addSalary: (id: string, data: { basicSalary: number; sscDeclaredSalary: number | null; effectiveFrom: string; allowances: object[] }) =>
    api.post(`/employees/${id}/salary`, data),

  getDepartments: () =>
    api.get<ApiDepartment[]>('/employees/departments').then(r => r.data),

  getBranches: () =>
    api.get<ApiBranch[]>('/employees/branches').then(r => r.data),

  getPayslipHistory: (id: string) =>
    api.get<PayslipHistoryResponse>(`/employees/${id}/payslip-history`).then(r => r.data),

  getAdjustments: (id: string) =>
    api.get<ApiAdjustment[]>(`/employees/${id}/adjustments`).then(r => r.data),

  addAdjustment: (id: string, data: object) =>
    api.post<ApiAdjustment>(`/employees/${id}/adjustments`, data).then(r => r.data),

  deleteAdjustment: (empId: string, adjId: string) =>
    api.delete(`/employees/${empId}/adjustments/${adjId}`),
}

export interface ApiAdjustment {
  id: string
  type: 'Bonus' | 'Deduction'
  nameAr: string
  nameEn: string
  amount: number
  applicableMonth?: number
  applicableYear?: number
  isRecurring: boolean
  notes?: string
  createdAt: string
}

export interface PayslipEntry {
  year: number; month: number; isPartial: boolean
  daysWorked: number; daysInMonth: number
  grossSalary: number; declaredSscSalary: number
  sscFrozen: boolean; sscBase: number; sscCapApplied: boolean
  sscEmployeeShare: number; sscEmployerShare: number
  incomeTax: number; netSalary: number
}

export interface PayslipHistoryResponse {
  employee: {
    id: string; firstNameEn: string; lastNameEn: string; firstNameAr: string; lastNameAr: string
    employeeCode: string; hireDate: string; nationalId: string
    department?: { id: string; name: string }
  }
  payslips: PayslipEntry[]
}
