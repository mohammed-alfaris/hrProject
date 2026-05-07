import { api } from '../lib/api'

export interface LeaveRequest {
  id: string; employeeId: string; employeeName: string
  startDate: string; endDate: string; daysRequested: number
  reason?: string; status: string; createdAt: string
  approvedAt?: string; rejectionNote?: string
  leaveType: { code: string; name: string }
}

export interface LeaveBalance {
  id: string; leaveTypeId: string; year: number
  entitledDays: number; usedDays: number; remainingDays: number
  leaveType: { code: string; name: string; nameAr: string; nameEn: string; isPaid: boolean }
}

export interface LeaveType {
  id: string; code: string; name: string; nameAr: string; nameEn: string; isPaid: boolean; maxDays: number
}

export interface LeaveRequestsResponse {
  total: number; page: number; pageSize: number; items: LeaveRequest[]
}

export const leavesService = {
  listRequests: (params?: { status?: string; employeeId?: string; page?: number; pageSize?: number }) =>
    api.get<LeaveRequestsResponse>('/leaves/requests', { params }).then(r => r.data),

  getBalance: (employeeId: string, year?: number) =>
    api.get<LeaveBalance[]>(`/leaves/balance/${employeeId}`, { params: { year } }).then(r => r.data),

  getTypes: () =>
    api.get<LeaveType[]>('/leaves/types').then(r => r.data),

  approve: (id: string) =>
    api.put(`/leaves/requests/${id}/approve`),

  reject: (id: string, note?: string) =>
    api.put(`/leaves/requests/${id}/reject`, { note }),

  deductBalance: (employeeId: string, data: { days: number; year?: number; leaveTypeCode?: string; reason?: string; attendanceDate?: string; attendanceMinutes?: number }) =>
    api.post<{ entitledDays: number; usedDays: number; remainingDays: number }>(`/leaves/balance/deduct/${employeeId}`, data).then(r => r.data),
}

export interface EarlyLeaveRequest {
  id: string
  employeeId: string
  employeeName: string
  date: string
  startTime: string
  endTime: string
  minutes: number
  reason?: string
  status: 'PendingManager' | 'PendingHr' | 'Approved' | 'Rejected'
  managerId?: string | null
  managerApprovedAt?: string | null
  hrApprovedAt?: string | null
  rejectedAt?: string | null
  rejectionNote?: string | null
  createdAt: string
}

/** Row shape returned by `GET /early-leaves/list` — joins employee + department. */
export interface EarlyLeaveRow {
  id: string
  employeeId: string
  employeeName: string
  employeeNameEn: string
  departmentId?: string | null
  departmentNameAr?: string | null
  departmentNameEn?: string | null
  date: string
  startTime: string
  endTime: string
  minutes: number
  reason?: string
  kind: 'Personal' | 'Work'
  status: 'PendingManager' | 'PendingHr' | 'Approved' | 'Rejected' | 'Cancelled'
  actualOutAt?: string | null
  actualInAt?: string | null
  actualOutInRange?: boolean | null
  actualInInRange?: boolean | null
  /** True when leave.endTime == employee's WorkEnd — i.e., a boundary leave that
   *  closes the day. UI renders endTime as the implicit "return" when no return
   *  scan happened. */
  isEveningBoundary?: boolean
}

export const earlyLeavesService = {
  listForEmployee: (employeeId: string) =>
    api.get<EarlyLeaveRequest[]>(`/early-leaves/employee/${employeeId}`).then(r => r.data),

  /** Admin sweep across all employees in a date range. Powers the مغادرات tab. */
  list: (params: { from: string; to: string; departmentId?: string; employeeId?: string }) =>
    api.get<EarlyLeaveRow[]>('/early-leaves/list', { params }).then(r => r.data),

  /** Phase 15: cancel an Approved مغادرة that hasn't been scanned yet.
   *  Owner or admin. Returns 409 if ActualOutAt or ActualInAt is set. */
  cancel: (id: string) =>
    api.post(`/early-leaves/${id}/cancel`).then(r => r.data),

  /** Phase 15: admin marks an unused Approved مغادرة as taken (employee forgot to scan). */
  markTaken: (id: string) =>
    api.post(`/early-leaves/${id}/mark-taken`).then(r => r.data),
}
