export type AttendanceGpsStatus = 'WithinGeo' | 'OutsideGeo' | 'MockGps'

export interface AttendanceRecord {
  id: string
  employeeId: string
  employeeNameEn: string
  employeeNameAr: string
  employeeCode: string
  photoUrl?: string
  date: string
  checkInAt?: string
  checkOutAt?: string
  checkInLat?: number
  checkInLng?: number
  checkOutLat?: number
  checkOutLng?: number
  branchNameEn?: string
  branchNameAr?: string
  isWithinGeo: boolean
  mockGpsFlag: boolean
  gpsStatus: AttendanceGpsStatus
  workedHours?: number
}

export interface AttendanceSummary {
  date: string
  totalEmployees: number
  presentCount: number
  absentCount: number
  onLeaveCount: number
  lateCount: number
  attendanceRate: number
}
