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
}
