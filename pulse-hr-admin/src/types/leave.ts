export type LeaveStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled'
export type LeaveTypeCode = 'ANNUAL' | 'SICK' | 'MATERNITY' | 'UNPAID'

export interface LeaveType {
  id: string
  code: LeaveTypeCode
  nameAr: string
  nameEn: string
  isPaid: boolean
  maxDays: number
}

export interface LeaveBalance {
  leaveTypeId: string
  leaveTypeCode: LeaveTypeCode
  leaveTypeNameEn: string
  leaveTypeNameAr: string
  year: number
  entitledDays: number
  usedDays: number
  remainingDays: number
}

export interface LeaveRequest {
  id: string
  employeeId: string
  employeeNameEn: string
  employeeNameAr: string
  employeeCode: string
  photoUrl?: string
  departmentName?: string
  leaveType: LeaveType
  startDate: string
  endDate: string
  daysRequested: number
  reason?: string
  status: LeaveStatus
  approvedBy?: string
  approvedAt?: string
  rejectionNote?: string
  createdAt: string
}

export interface SubmitLeaveRequestDto {
  leaveTypeId: string
  startDate: string
  endDate: string
  reason?: string
}
