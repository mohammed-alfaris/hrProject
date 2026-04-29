import { api } from '../lib/api'

export type NotificationKind =
  | 'LeaveRequested' | 'LeaveApproved' | 'LeaveRejected'
  | 'PayrollPosted'
  | 'EarlyLeaveRequested' | 'EarlyLeaveApproved' | 'EarlyLeaveRejected'
  | 'ContractExpiring' | 'ProbationEnding' | 'DocumentExpiring'
  | 'Other'

export interface ApiNotification {
  id: string
  userId?: string | null
  role?: string | null
  kind: NotificationKind
  titleAr: string
  titleEn: string
  bodyAr?: string | null
  bodyEn?: string | null
  url?: string | null
  isRead: boolean
  readAt?: string | null
  createdAt: string
}

export const notificationsService = {
  list: (unreadOnly = false) =>
    api.get<ApiNotification[]>('/notifications', { params: { unreadOnly } }).then(r => r.data),

  unreadCount: () =>
    api.get<{ count: number }>('/notifications/unread-count').then(r => r.data),

  markRead: (id: string) =>
    api.put(`/notifications/${id}/read`),

  markAllRead: () =>
    api.put('/notifications/read-all'),
}
