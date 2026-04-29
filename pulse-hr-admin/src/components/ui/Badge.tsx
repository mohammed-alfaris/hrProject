import React from 'react'
import { useTranslation } from 'react-i18next'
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
  const { t } = useTranslation()
  const variant: Record<EmployeeStatus, BadgeVariant> = {
    Active: 'success',
    Inactive: 'neutral',
    OnLeave: 'warning',
    Terminated: 'error',
  }
  return <Badge variant={variant[status]}>{t(`employees.statuses.${status}`)}</Badge>
}

export function LeaveStatusBadge({ status }: { status: LeaveStatus }) {
  const { t } = useTranslation()
  const variant: Record<LeaveStatus, BadgeVariant> = {
    Pending: 'warning',
    Approved: 'success',
    Rejected: 'error',
    Cancelled: 'neutral',
  }
  return <Badge variant={variant[status]}>{t(`leaves.statuses.${status}`)}</Badge>
}

export function PayrollStatusBadge({ status }: { status: PayrollEntryStatus }) {
  const { t } = useTranslation()
  const variant: Record<PayrollEntryStatus, BadgeVariant> = {
    Calculated: 'success',
    PendingReview: 'neutral',
    Error: 'error',
  }
  return <Badge variant={variant[status]}>{t(`payroll.statuses.${status}`)}</Badge>
}
