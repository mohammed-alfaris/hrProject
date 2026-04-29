import { api } from '../lib/api'

export interface AttendanceRecord {
  id: string; employeeId: string; employeeName: string
  date: string; checkInAt?: string; checkOutAt?: string
  isWithinGeo: boolean; mockGpsFlag: boolean; lateMinutes?: number | null
  checkOutLateMinutes?: number | null; deviceId?: string; ipAddress?: string
}

export interface AttendanceResponse {
  total: number; page: number; pageSize: number; items: AttendanceRecord[]
}

export interface AttendanceCredit {
  employeeId: string
  date: string
  minutes: number
  mode?: string
}

export const attendanceService = {
  list: (params?: { employeeId?: string; from?: string; to?: string; mockGpsOnly?: boolean; page?: number; pageSize?: number }) =>
    api.get<AttendanceResponse>('/attendance', { params }).then(r => r.data),

  getCredits: (params?: { from?: string; to?: string }) =>
    api.get<AttendanceCredit[]>('/attendance/credits', { params }).then(r => r.data),
}
