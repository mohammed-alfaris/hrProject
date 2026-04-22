export type EmployeeStatus = 'Active' | 'Inactive' | 'OnLeave' | 'Terminated'
export type ContractType = 'Limited' | 'Unlimited'
export type Gender = 'Male' | 'Female'
export type MaritalStatus = 'Single' | 'Married' | 'Divorced' | 'Widowed'

export interface Department {
  id: string
  nameAr: string
  nameEn: string
}

export interface Branch {
  id: string
  nameAr: string
  nameEn: string
  latitude: number
  longitude: number
  radiusM: number
}

export interface JobTitle {
  id: string
  nameAr: string
  nameEn: string
  departmentId: string
}

export interface Allowance {
  id: string
  type: 'Housing' | 'Transport' | 'Technical' | 'Other'
  nameAr: string
  nameEn: string
  amount: number
  isSscSubject: boolean
  isTaxSubject: boolean
}

export interface SalaryStructure {
  id: string
  basicSalary: number
  effectiveFrom: string
  isCurrent: boolean
  allowances: Allowance[]
}

export interface Contract {
  id: string
  type: ContractType
  startDate: string
  endDate?: string
  probationEnd?: string
  isActive: boolean
}

export interface Employee {
  id: string
  employeeCode: string
  firstNameAr: string
  lastNameAr: string
  firstNameEn: string
  lastNameEn: string
  nationalId: string
  sscNumber?: string
  birthDate?: string
  gender?: Gender
  maritalStatus?: MaritalStatus
  phone?: string
  email?: string
  photoUrl?: string
  department?: Department
  jobTitle?: JobTitle
  branch?: Branch
  status: EmployeeStatus
  hireDate: string
  terminationDate?: string
  isSscExempt: boolean
  currentSalary?: SalaryStructure
  currentContract?: Contract
}

export interface EmployeeListItem {
  id: string
  employeeCode: string
  firstNameAr: string
  lastNameAr: string
  firstNameEn: string
  lastNameEn: string
  nationalId: string
  sscNumber?: string
  photoUrl?: string
  phone?: string
  email?: string
  department?: Department
  jobTitle?: JobTitle
  branch?: Branch
  status: EmployeeStatus
  hireDate: string
  basicSalary?: number
  isSscExempt?: boolean
}

export interface CreateEmployeeDto {
  firstNameAr: string
  lastNameAr: string
  firstNameEn: string
  lastNameEn: string
  nationalId: string
  sscNumber?: string
  birthDate?: string
  gender?: Gender
  maritalStatus?: MaritalStatus
  phone?: string
  email?: string
  departmentId: string
  jobTitleId?: string
  branchId: string
  hireDate: string
  contractType: ContractType
  contractEndDate?: string
  basicSalary: number
  allowances?: Omit<Allowance, 'id'>[]
}
