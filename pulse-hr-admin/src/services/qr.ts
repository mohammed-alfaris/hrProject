import { api } from '../lib/api'

export interface QrIssueResponse {
  token: string
  issuedAt: string       // ISO datetime
  expiresAt: string      // ISO datetime
  qrPayload: string      // The string to encode in the QR code
}

export interface QrBranch {
  id: string
  nameEn: string
  nameAr: string
}

export const qrService = {
  /**
   * Public listing of branches for the kiosk dropdown. Authless — the page must
   * stay openable on an unattended display.
   */
  branches: () =>
    api.get<QrBranch[]>('/attendance/qr/branches').then(r => r.data),

  /**
   * Issue a fresh kiosk QR token for a branch. Returns the same token if a live
   * one already exists (idempotent), so the kiosk QR rotates ~once per minute.
   */
  issue: (branchId: string, boundUserId?: string | null) =>
    api.post<QrIssueResponse>('/attendance/qr/issue', { branchId, boundUserId: boundUserId ?? null })
       .then(r => r.data),
}
