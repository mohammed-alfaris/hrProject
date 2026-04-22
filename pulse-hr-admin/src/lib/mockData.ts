import type { EmployeeListItem } from '../types/employee'
import type { PayrollRun, PayrollEntry } from '../types/payroll'
import type { LeaveRequest } from '../types/leave'
import type { AttendanceRecord } from '../types/attendance'
import type { SscMonthlyReport, TaxBracket, TaxExemption } from '../types/ssc'

export const MOCK_DEPARTMENTS = [
  { id: 'd1', nameAr: 'الهندسة', nameEn: 'Engineering' },
  { id: 'd2', nameAr: 'الموارد البشرية', nameEn: 'Human Resources' },
  { id: 'd3', nameAr: 'العمليات', nameEn: 'Operations' },
  { id: 'd4', nameAr: 'المبيعات', nameEn: 'Sales' },
  { id: 'd5', nameAr: 'المالية', nameEn: 'Finance' },
  { id: 'd6', nameAr: 'التسويق', nameEn: 'Marketing' },
]

export const MOCK_BRANCHES = [
  { id: 'b1', nameAr: 'عمّان', nameEn: 'Amman', latitude: 31.9539, longitude: 35.9106, radiusM: 200 },
  { id: 'b2', nameAr: 'العقبة', nameEn: 'Aqaba', latitude: 29.5321, longitude: 35.0063, radiusM: 150 },
  { id: 'b3', nameAr: 'إربد', nameEn: 'Irbid', latitude: 32.5556, longitude: 35.8500, radiusM: 150 },
]

export const MOCK_EMPLOYEES: EmployeeListItem[] = [
  {
    id: 'e1', employeeCode: 'ENG-001',
    firstNameEn: 'Layla', lastNameEn: 'Mansour', firstNameAr: 'ليلى', lastNameAr: 'منصور',
    nationalId: '9820471635', sscNumber: '102938475',
    photoUrl: 'https://i.pravatar.cc/150?img=47',
    department: { id: 'd1', nameAr: 'الهندسة', nameEn: 'Engineering' },
    jobTitle: { id: 'j1', nameAr: 'مصممة منتجات أولى', nameEn: 'Senior Product Designer', departmentId: 'd1' },
    branch: { id: 'b1', nameAr: 'عمّان', nameEn: 'Amman', latitude: 31.9539, longitude: 35.9106, radiusM: 200 },
    status: 'Active', hireDate: '2020-03-15', basicSalary: 2450,
  },
  {
    id: 'e2', employeeCode: 'FIN-001',
    firstNameEn: 'Omar', lastNameEn: 'Haddad', firstNameAr: 'عمر', lastNameAr: 'حداد',
    nationalId: '9751028344', sscNumber: '293847561',
    photoUrl: 'https://i.pravatar.cc/150?img=12',
    department: { id: 'd5', nameAr: 'المالية', nameEn: 'Finance' },
    jobTitle: { id: 'j2', nameAr: 'مراقب مالي', nameEn: 'Financial Controller', departmentId: 'd5' },
    branch: { id: 'b2', nameAr: 'العقبة', nameEn: 'Aqaba', latitude: 29.5321, longitude: 35.0063, radiusM: 150 },
    status: 'Active', hireDate: '2019-07-01', basicSalary: 3100,
  },
  {
    id: 'e3', employeeCode: 'HR-001',
    firstNameEn: 'Nour', lastNameEn: 'Ali', firstNameAr: 'نور', lastNameAr: 'علي',
    nationalId: '9912384756', sscNumber: '938475612',
    photoUrl: 'https://i.pravatar.cc/150?img=48',
    department: { id: 'd2', nameAr: 'الموارد البشرية', nameEn: 'Human Resources' },
    jobTitle: { id: 'j3', nameAr: 'أخصائية موارد بشرية', nameEn: 'HR Specialist', departmentId: 'd2' },
    branch: { id: 'b3', nameAr: 'إربد', nameEn: 'Irbid', latitude: 32.5556, longitude: 35.8500, radiusM: 150 },
    status: 'Active', hireDate: '2022-01-10', basicSalary: 1850,
  },
  {
    id: 'e4', employeeCode: 'OPS-001',
    firstNameEn: 'Ahmad', lastNameEn: 'Hassan', firstNameAr: 'أحمد', lastNameAr: 'حسن',
    nationalId: '9876543210', sscNumber: '384756129',
    department: { id: 'd3', nameAr: 'العمليات', nameEn: 'Operations' },
    jobTitle: { id: 'j4', nameAr: 'مدير عمليات', nameEn: 'Operations Manager', departmentId: 'd3' },
    branch: { id: 'b1', nameAr: 'عمّان', nameEn: 'Amman', latitude: 31.9539, longitude: 35.9106, radiusM: 200 },
    status: 'Active', hireDate: '2018-05-20', basicSalary: 1200,
  },
  {
    id: 'e5', employeeCode: 'SAL-001',
    firstNameEn: 'Sara', lastNameEn: 'Al-Fayed', firstNameAr: 'سارة', lastNameAr: 'الفايد',
    nationalId: '8765432109', sscNumber: '475612938',
    photoUrl: 'https://i.pravatar.cc/150?img=25',
    department: { id: 'd4', nameAr: 'المبيعات', nameEn: 'Sales' },
    jobTitle: { id: 'j5', nameAr: 'مديرة مبيعات', nameEn: 'Sales Director', departmentId: 'd4' },
    branch: { id: 'b1', nameAr: 'عمّان', nameEn: 'Amman', latitude: 31.9539, longitude: 35.9106, radiusM: 200 },
    status: 'Active', hireDate: '2017-09-01', basicSalary: 4000,
  },
  {
    id: 'e6', employeeCode: 'MKT-001',
    firstNameEn: 'Zaid', lastNameEn: 'Al-Masri', firstNameAr: 'زيد', lastNameAr: 'المصري',
    nationalId: '7654321098', sscNumber: '561293847',
    department: { id: 'd6', nameAr: 'التسويق', nameEn: 'Marketing' },
    jobTitle: { id: 'j6', nameAr: 'مدير تسويق', nameEn: 'Marketing Manager', departmentId: 'd6' },
    branch: { id: 'b1', nameAr: 'عمّان', nameEn: 'Amman', latitude: 31.9539, longitude: 35.9106, radiusM: 200 },
    status: 'OnLeave', hireDate: '2021-03-08', basicSalary: 1450,
  },
]

export const MOCK_PAYROLL_RUN: PayrollRun = {
  id: 'pr1', month: 10, year: 2023,
  runDate: '2023-10-25',
  status: 'UnderReview',
  totalGross: 142500,
  totalSscEmployee: 10687.5,
  totalSscEmployer: 20325,
  totalTax: 8420,
  totalNet: 123393,
  employeeCount: 142,
}

export const MOCK_PAYROLL_ENTRIES: PayrollEntry[] = [
  {
    id: 'pe1', employeeId: 'e4', employeeCode: 'OPS-001',
    employeeNameEn: 'Ahmad Hassan', employeeNameAr: 'أحمد حسن',
    departmentName: 'Engineering',
    basicSalary: 1200, totalAllowances: 150, grossSalary: 1350,
    sscBase: 1350, sscEmployeeShare: 101.25, sscEmployerShare: 192.375,
    taxableIncome: 7200, incomeTaxMonthly: 15.50,
    otherDeductions: 0, netSalary: 1233.25, sscCapApplied: false, status: 'Calculated',
  },
  {
    id: 'pe2', employeeId: 'e5', employeeCode: 'SAL-001',
    employeeNameEn: 'Sara Al-Fayed', employeeNameAr: 'سارة الفايد',
    photoUrl: 'https://i.pravatar.cc/150?img=25',
    departmentName: 'Sales',
    basicSalary: 4000, totalAllowances: 500, grossSalary: 4500,
    sscBase: 3500, sscEmployeeShare: 262.50, sscEmployerShare: 498.75,
    taxableIncome: 45000, incomeTaxMonthly: 420,
    otherDeductions: 0, netSalary: 3817.50, sscCapApplied: true, status: 'Calculated',
  },
  {
    id: 'pe3', employeeId: 'e6', employeeCode: 'MKT-001',
    employeeNameEn: 'Zaid Al-Masri', employeeNameAr: 'زيد المصري',
    departmentName: 'Marketing',
    basicSalary: 800, totalAllowances: 250, grossSalary: 1050,
    sscBase: 1050, sscEmployeeShare: 78.75, sscEmployerShare: 149.625,
    taxableIncome: 3600, incomeTaxMonthly: 0,
    otherDeductions: 0, netSalary: 971.25, sscCapApplied: false, status: 'PendingReview',
  },
  {
    id: 'pe4', employeeId: 'e1', employeeCode: 'ENG-001',
    employeeNameEn: 'Layla Mansour', employeeNameAr: 'ليلى منصور',
    photoUrl: 'https://i.pravatar.cc/150?img=47',
    departmentName: 'Engineering',
    basicSalary: 2450, totalAllowances: 400, grossSalary: 2850,
    sscBase: 2850, sscEmployeeShare: 213.75, sscEmployerShare: 406.125,
    taxableIncome: 25200, incomeTaxMonthly: 87.50,
    otherDeductions: 0, netSalary: 2548.75, sscCapApplied: false, status: 'Calculated',
  },
  {
    id: 'pe5', employeeId: 'e2', employeeCode: 'FIN-001',
    employeeNameEn: 'Omar Haddad', employeeNameAr: 'عمر حداد',
    photoUrl: 'https://i.pravatar.cc/150?img=12',
    departmentName: 'Finance',
    basicSalary: 3100, totalAllowances: 600, grossSalary: 3700,
    sscBase: 3500, sscEmployeeShare: 262.50, sscEmployerShare: 498.75,
    taxableIncome: 35400, incomeTaxMonthly: 245,
    otherDeductions: 0, netSalary: 3192.50, sscCapApplied: true, status: 'Calculated',
  },
]

export const MOCK_LEAVE_REQUESTS: LeaveRequest[] = [
  {
    id: 'lr1', employeeId: 'e3', employeeCode: 'HR-001',
    employeeNameEn: 'Nour Ali', employeeNameAr: 'نور علي',
    photoUrl: 'https://i.pravatar.cc/150?img=48',
    departmentName: 'Human Resources',
    leaveType: { id: 'lt1', code: 'ANNUAL', nameAr: 'إجازة سنوية', nameEn: 'Annual Leave', isPaid: true, maxDays: 14 },
    startDate: '2023-10-20', endDate: '2023-10-22', daysRequested: 3,
    reason: 'Family vacation',
    status: 'Approved', approvedBy: 'Admin', approvedAt: '2023-10-10T09:00:00Z',
    createdAt: '2023-10-05T08:30:00Z',
  },
  {
    id: 'lr2', employeeId: 'e4', employeeCode: 'OPS-001',
    employeeNameEn: 'Ahmad Hassan', employeeNameAr: 'أحمد حسن',
    departmentName: 'Operations',
    leaveType: { id: 'lt2', code: 'SICK', nameAr: 'إجازة مرضية', nameEn: 'Sick Leave', isPaid: true, maxDays: 14 },
    startDate: '2023-10-18', endDate: '2023-10-19', daysRequested: 2,
    reason: 'Medical appointment',
    status: 'Pending',
    createdAt: '2023-10-17T07:00:00Z',
  },
  {
    id: 'lr3', employeeId: 'e1', employeeCode: 'ENG-001',
    employeeNameEn: 'Layla Mansour', employeeNameAr: 'ليلى منصور',
    photoUrl: 'https://i.pravatar.cc/150?img=47',
    departmentName: 'Engineering',
    leaveType: { id: 'lt1', code: 'ANNUAL', nameAr: 'إجازة سنوية', nameEn: 'Annual Leave', isPaid: true, maxDays: 21 },
    startDate: '2023-11-05', endDate: '2023-11-10', daysRequested: 6,
    status: 'Pending',
    createdAt: '2023-10-20T10:00:00Z',
  },
  {
    id: 'lr4', employeeId: 'e6', employeeCode: 'MKT-001',
    employeeNameEn: 'Zaid Al-Masri', employeeNameAr: 'زيد المصري',
    departmentName: 'Marketing',
    leaveType: { id: 'lt1', code: 'ANNUAL', nameAr: 'إجازة سنوية', nameEn: 'Annual Leave', isPaid: true, maxDays: 14 },
    startDate: '2023-10-15', endDate: '2023-10-25', daysRequested: 11,
    status: 'Approved',
    createdAt: '2023-10-10T08:00:00Z',
  },
]

export const MOCK_ATTENDANCE: AttendanceRecord[] = [
  {
    id: 'a1', employeeId: 'e1', employeeCode: 'ENG-001',
    employeeNameEn: 'Layla Mansour', employeeNameAr: 'ليلى منصور',
    photoUrl: 'https://i.pravatar.cc/150?img=47',
    date: '2023-10-24',
    checkInAt: '2023-10-24T08:55:00Z', checkOutAt: '2023-10-24T17:10:00Z',
    checkInLat: 31.9541, checkInLng: 35.9108,
    branchNameEn: 'Amman', branchNameAr: 'عمّان',
    isWithinGeo: true, mockGpsFlag: false, gpsStatus: 'WithinGeo', workedHours: 8.25,
  },
  {
    id: 'a2', employeeId: 'e2', employeeCode: 'FIN-001',
    employeeNameEn: 'Omar Haddad', employeeNameAr: 'عمر حداد',
    photoUrl: 'https://i.pravatar.cc/150?img=12',
    date: '2023-10-24',
    checkInAt: '2023-10-24T09:02:00Z', checkOutAt: '2023-10-24T17:00:00Z',
    checkInLat: 29.5325, checkInLng: 35.0067,
    branchNameEn: 'Aqaba', branchNameAr: 'العقبة',
    isWithinGeo: true, mockGpsFlag: false, gpsStatus: 'WithinGeo', workedHours: 7.97,
  },
  {
    id: 'a3', employeeId: 'e4', employeeCode: 'OPS-001',
    employeeNameEn: 'Ahmad Hassan', employeeNameAr: 'أحمد حسن',
    date: '2023-10-24',
    checkInAt: '2023-10-24T10:30:00Z',
    checkInLat: 31.9900, checkInLng: 35.9300,
    branchNameEn: 'Amman', branchNameAr: 'عمّان',
    isWithinGeo: false, mockGpsFlag: false, gpsStatus: 'OutsideGeo', workedHours: undefined,
  },
  {
    id: 'a4', employeeId: 'e5', employeeCode: 'SAL-001',
    employeeNameEn: 'Sara Al-Fayed', employeeNameAr: 'سارة الفايد',
    photoUrl: 'https://i.pravatar.cc/150?img=25',
    date: '2023-10-24',
    checkInAt: '2023-10-24T08:42:00Z', checkOutAt: '2023-10-24T17:30:00Z',
    checkInLat: 31.9540, checkInLng: 35.9107,
    branchNameEn: 'Amman', branchNameAr: 'عمّان',
    isWithinGeo: false, mockGpsFlag: true, gpsStatus: 'MockGps', workedHours: 8.8,
  },
]

export const MOCK_SSC_REPORT: SscMonthlyReport = {
  year: 2023, month: 10,
  entries: [
    {
      employeeId: 'e1', employeeCode: 'ENG-001',
      employeeNameEn: 'Layla Mansour', employeeNameAr: 'ليلى منصور',
      sscNumber: '102938475',
      grossSalary: 2850, sscBase: 2850,
      employeeShare: 213.75, employerShare: 406.125, totalContribution: 619.875, capApplied: false,
    },
    {
      employeeId: 'e2', employeeCode: 'FIN-001',
      employeeNameEn: 'Omar Haddad', employeeNameAr: 'عمر حداد',
      sscNumber: '293847561',
      grossSalary: 3700, sscBase: 3500,
      employeeShare: 262.5, employerShare: 498.75, totalContribution: 761.25, capApplied: true,
    },
    {
      employeeId: 'e5', employeeCode: 'SAL-001',
      employeeNameEn: 'Sara Al-Fayed', employeeNameAr: 'سارة الفايد',
      sscNumber: '475612938',
      grossSalary: 4500, sscBase: 3500,
      employeeShare: 262.5, employerShare: 498.75, totalContribution: 761.25, capApplied: true,
    },
    {
      employeeId: 'e3', employeeCode: 'HR-001',
      employeeNameEn: 'Nour Ali', employeeNameAr: 'نور علي',
      sscNumber: '938475612',
      grossSalary: 1850, sscBase: 1850,
      employeeShare: 138.75, employerShare: 263.625, totalContribution: 402.375, capApplied: false,
    },
  ],
  totalEmployeeShare: 877.5,
  totalEmployerShare: 1667.25,
  totalContribution: 2544.75,
  employeesAtCap: 2,
}

export const MOCK_TAX_BRACKETS: TaxBracket[] = [
  { id: 'tb1', effectiveYear: 2024, lowerBound: 0, upperBound: 5000, rate: 0.05, sortOrder: 1 },
  { id: 'tb2', effectiveYear: 2024, lowerBound: 5000, upperBound: 10000, rate: 0.10, sortOrder: 2 },
  { id: 'tb3', effectiveYear: 2024, lowerBound: 10000, upperBound: 15000, rate: 0.15, sortOrder: 3 },
  { id: 'tb4', effectiveYear: 2024, lowerBound: 15000, upperBound: 20000, rate: 0.20, sortOrder: 4 },
  { id: 'tb5', effectiveYear: 2024, lowerBound: 20000, upperBound: 1000000, rate: 0.25, sortOrder: 5 },
]

export const MOCK_TAX_EXEMPTION: TaxExemption = {
  id: 'te1', effectiveYear: 2024,
  individualAmount: 9000,
  familyAmount: 18000,
}

export const MOCK_ACTIVITY = [
  { id: '1', icon: 'check_circle', text: 'Fatima Al-Zahra approved a leave request for', bold: 'Ahmad Yassin', time: '2 hours ago', dept: 'Engineering Dept.' },
  { id: '2', icon: 'person_add', text: 'New employee onboarding completed for', bold: 'Sara Nabil', time: 'Yesterday', dept: 'Marketing Dept.' },
  { id: '3', icon: 'payments', text: 'Payroll batch', bold: 'PR-2023-10', time: 'Yesterday', dept: 'Finance — ready for final review.' },
]
