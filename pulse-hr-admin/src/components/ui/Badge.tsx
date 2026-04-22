import React from 'react'
import type { EmployeeStatus } from '../../types/employee'
import type { LeaveStatus } from '../../types/leave'
import type { PayrollEntryStatus } from '../../types/payroll'

type BadgeVariant = 'success' | 'error' | 'warning' | 'neutral' | 'primary' | 'dept'

interface BadgeProps {
  variant?: BadgeVariant
  children: React.ReactNode
  className?: string
}

export function Badge({ variant = 'neutral', children, className = '' }: BadgeProps) {
  return <span className={`badge badge-${variant} ${className}`}>{children}</span>
}

export function EmployeeStatusBadge({ status }: { status: EmployeeStatus }) {
  const map: Record<EmployeeStatus, { variant: BadgeVariant; label: string }> = {
    Active: { variant: 'success', label: 'Active' },
    Inactive: { variant: 'neutral', label: 'Inactive' },
    OnLeave: { variant: 'warning', label: 'On Leave' },
    Terminated: { variant: 'error', label: 'Terminated' },
  }
  const { variant, label } = map[status]
  return <Badge variant={variant}>{label}</Badge>
}

export function LeaveStatusBadge({ status }: { status: LeaveStatus }) {
  const map: Record<LeaveStatus, { variant: BadgeVariant; label: string }> = {
    Pending: { variant: 'warning', label: 'Pending' },
    Approved: { variant: 'success', label: 'Approved' },
    Rejected: { variant: 'error', label: 'Rejected' },
    Cancelled: { variant: 'neutral', label: 'Cancelled' },
  }
  const { variant, label } = map[status]
  return <Badge variant={variant}>{label}</Badge>
}

export function PayrollStatusBadge({ status }: { status: PayrollEntryStatus }) {
  const map: Record<PayrollEntryStatus, { variant: BadgeVariant; label: string }> = {
    Calculated: { variant: 'success', label: 'Calculated' },
    PendingReview: { variant: 'neutral', label: 'Pending Review' },
    Error: { variant: 'error', label: 'Error' },
  }
  const { variant, label } = map[status]
  return <Badge variant={variant}>{label}</Badge>
}
