import { api } from '../lib/api'

/**
 * Phase 15: one row per (employee, date). Server derives effective missing minutes
 * from late + early + leaveOverrun, considering same-day approved leaves. Multi-segment
 * + gap math retired.
 */
export interface AttendanceRecord {
  id: string
  employeeId: string
  employeeName: string
  date: string
  checkInAt?: string
  checkOutAt?: string
  isWithinGeo: boolean
  isCheckOutWithinGeo?: boolean | null
  mockGpsFlag: boolean
  deviceId?: string
  ipAddress?: string
  lateMinutes: number          // derived from CheckInAt vs effective_start
  earlyMinutes: number         // derived from CheckOutAt vs effective_end
  leaveOverrunMinutes: number  // late-return tail past leave.EndTime
  effectiveMissing: number     // late + early + leaveOverrun
  leaves?: AttendanceLeavePunch[]
}

export interface AttendanceLeavePunch {
  id: string
  startTime: string         // 'HH:mm'
  endTime: string           // 'HH:mm'
  minutes: number
  kind: 'Personal' | 'Work'
  status: 'PendingManager' | 'PendingHr' | 'Approved' | 'Rejected' | 'Cancelled'
  actualOutAt?: string | null
  actualInAt?: string | null
  actualOutInRange?: boolean | null
  actualInInRange?: boolean | null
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
