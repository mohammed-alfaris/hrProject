import { api } from '../lib/api'

export interface QrIssueResponse {
  token: string
  issuedAt: string       // ISO datetime
  expiresAt: string      // ISO datetime
  qrPayload: string      // The string to encode in the QR code
}

export const qrService = {
  /**
   * Issue a fresh kiosk QR token for a branch. Rotates out any previous active token.
   * Called every 5 seconds by the kiosk page.
   */
  issue: (branchId: string, boundUserId?: string | null) =>
    api.post<QrIssueResponse>('/attendance/qr/issue', { branchId, boundUserId: boundUserId ?? null })
       .then(r => r.data),
}
