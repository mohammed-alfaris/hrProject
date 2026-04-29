import { api } from '../lib/api'

export interface ApiAppUser {
  id: string
  username: string
  email: string
  role: 'SuperAdmin' | 'HRAdmin' | 'Manager' | 'Employee'
  isActive: boolean
  lastLoginAt?: string | null
  lockedUntil?: string | null
  failedLoginAttempts: number
  employeeId?: string | null
  employeeName?: string | null
}

export interface AppUserListResponse {
  total: number
  page: number
  pageSize: number
  items: ApiAppUser[]
}

export interface LoginAudit {
  id: string
  userId?: string | null
  username: string
  success: boolean
  failureReason?: string | null
  ipAddress?: string | null
  userAgent?: string | null
  at: string
}

export const usersService = {
  list: (params?: { q?: string; role?: string; page?: number; pageSize?: number }) =>
    api.get<AppUserListResponse>('/users', { params }).then((r) => r.data),

  get: (id: string) => api.get<ApiAppUser>(`/users/${id}`).then((r) => r.data),

  create: (data: { username: string; email: string; password: string; role: string; employeeId?: string | null }) =>
    api.post<{ id: string }>('/users', data).then((r) => r.data),

  update: (id: string, data: { email: string; role: string; isActive: boolean; employeeId?: string | null }) =>
    api.put(`/users/${id}`, data),

  resetPassword: (id: string, newPassword: string) =>
    api.post(`/users/${id}/reset-password`, { newPassword }),

  unlock: (id: string) => api.post(`/users/${id}/unlock`),

  deactivate: (id: string) => api.delete(`/users/${id}`),

  audits: (params?: { userId?: string; limit?: number }) =>
    api.get<LoginAudit[]>('/users/audits', { params }).then((r) => r.data),
}
