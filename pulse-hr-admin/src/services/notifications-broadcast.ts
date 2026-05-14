import { api } from '../lib/api'

export interface BroadcastRequest {
  titleAr: string
  titleEn: string
  bodyAr?: string
  bodyEn?: string
  imageUrl?: string
  /** Null/undefined or empty array → broadcast to every Active employee. */
  employeeIds?: string[]
}

export interface BroadcastResponse {
  recipients: number   // # of AppUsers who got pinged
  employees: number    // # of Employees matched
  sent: number         // == recipients (kept for legacy)
}

export const notificationsBroadcastService = {
  send: (data: BroadcastRequest) =>
    api.post<BroadcastResponse>('/notifications/broadcast', data).then(r => r.data),
}
