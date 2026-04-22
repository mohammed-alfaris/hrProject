import React from 'react'

interface KpiCardProps {
  icon: string
  iconBg?: string
  iconColor?: string
  title: string
  value: string | number
  subtitle?: string
  subtitleVariant?: 'success' | 'error' | 'warning' | 'neutral'
  highlight?: boolean
  action?: React.ReactNode
}

const subtitleColors = {
  success: 'text-success',
  error: 'text-error',
  warning: 'text-warning',
  neutral: 'text-on-surface-variant',
}

export function KpiCard({
  icon,
  iconBg = 'bg-primary-container/10',
  iconColor = 'text-primary-container',
  title,
  value,
  subtitle,
  subtitleVariant = 'neutral',
  highlight = false,
  action,
}: KpiCardProps) {
  return (
    <div
      className={`kpi-card flex flex-col gap-3 ${
        highlight ? 'bg-primary-container text-white' : ''
      }`}
    >
      <div className="flex items-start justify-between">
        <div
          className={`w-10 h-10 rounded-xl flex items-center justify-center ${
            highlight ? 'bg-white/20' : iconBg
          }`}
        >
          <span className={`material-symbols-outlined text-xl ${highlight ? 'text-white' : iconColor}`}>
            {icon}
          </span>
        </div>
        {action && <div className="text-xs">{action}</div>}
      </div>
      <div>
        <p className={`text-label-sm uppercase tracking-wider mb-1 ${highlight ? 'text-white/70' : 'text-on-surface-variant'}`}>
          {title}
        </p>
        <p className={`text-h2 font-bold leading-none ${highlight ? 'text-white' : 'text-on-surface'}`}>
          {value}
        </p>
        {subtitle && (
          <p className={`text-body-sm mt-1 ${highlight ? 'text-white/80' : subtitleColors[subtitleVariant]}`}>
            {subtitle}
          </p>
        )}
      </div>
    </div>
  )
}
