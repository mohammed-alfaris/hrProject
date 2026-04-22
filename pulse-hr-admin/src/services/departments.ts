import { api } from '../lib/api'

export interface ApiJobTitle {
  id: string
  nameAr: string
  nameEn: string
  name: string
  level: number
  reportsToJobTitleId: string | null
  employeeCount: number
}

export interface ApiDepartment {
  id: string
  nameAr: string
  nameEn: string
  name: string
  managerId: string | null
  workDays: number
  workStartTime: string | null   // "HH:mm"
  workEndTime: string | null     // "HH:mm"
  employeeCount: number
  jobTitles: ApiJobTitle[]
}

export interface DeptPayload {
  nameAr: string
  nameEn: string
  managerId: string | null
  workDays: number
  workStartTime: string | null
  workEndTime: string | null
}

export interface JobTitlePayload {
  nameAr: string
  nameEn: string
  level: number
  reportsToJobTitleId: string | null
}

export const departmentService = {
  list: () =>
    api.get<ApiDepartment[]>('/departments').then(r => r.data),

  get: (id: string) =>
    api.get<ApiDepartment>(`/departments/${id}`).then(r => r.data),

  create: (data: DeptPayload) =>
    api.post<ApiDepartment>('/departments', data).then(r => r.data),

  update: (id: string, data: DeptPayload) =>
    api.put(`/departments/${id}`, data),

  delete: (id: string) =>
    api.delete(`/departments/${id}`),

  getJobTitles: (deptId: string) =>
    api.get<ApiJobTitle[]>(`/departments/${deptId}/job-titles`).then(r => r.data),

  addJobTitle: (deptId: string, data: JobTitlePayload) =>
    api.post<ApiJobTitle>(`/departments/${deptId}/job-titles`, data).then(r => r.data),

  updateJobTitle: (deptId: string, jtId: string, data: JobTitlePayload) =>
    api.put(`/departments/${deptId}/job-titles/${jtId}`, data),

  deleteJobTitle: (deptId: string, jtId: string) =>
    api.delete(`/departments/${deptId}/job-titles/${jtId}`),
}

/** Work-days bitmask helpers */
export const WORK_DAY_FLAGS = [
  { bit: 1,  labelEn: 'Sun', labelAr: 'الأحد' },
  { bit: 2,  labelEn: 'Mon', labelAr: 'الاثنين' },
  { bit: 4,  labelEn: 'Tue', labelAr: 'الثلاثاء' },
  { bit: 8,  labelEn: 'Wed', labelAr: 'الأربعاء' },
  { bit: 16, labelEn: 'Thu', labelAr: 'الخميس' },
  { bit: 32, labelEn: 'Fri', labelAr: 'الجمعة' },
  { bit: 64, labelEn: 'Sat', labelAr: 'السبت' },
]

export const JORDAN_WORK_DAYS = 31  // Sun–Thu default
