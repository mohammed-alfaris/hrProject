import React, { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import { Avatar } from '../../../components/ui/Avatar'
import { LeaveStatusBadge } from '../../../components/ui/Badge'
import { Modal } from '../../../components/ui/Modal'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { leavesService } from '../../../services/leaves'
import { useAuthStore } from '../../../store/authStore'
import { EarlyLeavesTab } from '../components/EarlyLeavesTab'

type TopTab = 'requests' | 'early'

const PENDING_STATUSES = ['Pending', 'PendingManager', 'PendingHr']

export function LeaveManagementPage() {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const user = useAuthStore((s) => s.user)
  const [topTab, setTopTab] = useState<TopTab>('requests')
  const [filter, setFilter] = useState<string>('Pending')
  const [selected, setSelected] = useState<string | null>(null)
  const [rejectNote, setRejectNote] = useState('')
  const [action, setAction] = useState<'approve' | 'reject' | null>(null)
  const [page, setPage] = useState(1)

  // For "Pending" tab fetch all and client-side filter to the 3 pending variants;
  // the backend's status filter is exact-match only.
  const fetchStatus = filter === 'All' || filter === 'Pending' ? undefined : filter
  const { data, isLoading, refetch } = useQuery({
    queryKey: ['leave-requests', filter, page],
    queryFn: () => leavesService.listRequests({
      status: fetchStatus,
      page,
      pageSize: 20,
    }),
  })

  const { data: pendingCount } = useQuery({
    queryKey: ['leave-requests-pending-count'],
    queryFn: () => leavesService.listRequests({ pageSize: 100 }),
    select: (d) => d.items.filter((i: any) => PENDING_STATUSES.includes(i.status)).length,
  })

  const isHr = user?.role === 'SuperAdmin' || user?.role === 'HRAdmin'

  const canApprove = (req: any) => {
    if (req.status === 'PendingManager') {
      return !!user?.employeeId && req.managerId === user.employeeId
    }
    if (req.status === 'PendingHr' || req.status === 'Pending') {
      return isHr
    }
    return false
  }

  const approveMutation = useMutation({
    mutationFn: (id: string) => leavesService.approve(id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['leave-requests'] })
      qc.invalidateQueries({ queryKey: ['leave-requests-pending-count'] })
      setSelected(null); setAction(null)
    },
  })

  const rejectMutation = useMutation({
    mutationFn: ({ id, note }: { id: string; note?: string }) => leavesService.reject(id, note),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['leave-requests'] })
      qc.invalidateQueries({ queryKey: ['leave-requests-pending-count'] })
      setSelected(null); setAction(null); setRejectNote('')
    },
  })

  const allItems = data?.items ?? []
  const items = filter === 'Pending'
    ? allItems.filter((r: any) => PENDING_STATUSES.includes(r.status))
    : allItems
  const selectedRequest = items.find((r) => r.id === selected)

  const handleConfirm = () => {
    if (!selected) return
    if (action === 'approve') approveMutation.mutate(selected)
    else if (action === 'reject') rejectMutation.mutate({ id: selected, note: rejectNote || undefined })
  }

  const isPending = approveMutation.isPending || rejectMutation.isPending

  return (
    <div className="space-y-6">
      <PageHeader title={t('leaves.title')} subtitle={t('leaves.subtitle')} />

      {/* Top-level tabs: requests vs early leaves */}
      <div className="flex gap-2 border-b border-outline-variant/30">
        {(['requests', 'early'] as TopTab[]).map((tab) => (
          <button
            key={tab}
            onClick={() => setTopTab(tab)}
            className={`px-5 py-2.5 text-label-md font-medium border-b-2 transition-colors -mb-px ${
              topTab === tab
                ? 'border-primary text-primary'
                : 'border-transparent text-on-surface-variant hover:text-on-surface'
            }`}
          >
            {t(`leaves.topTab.${tab}`)}
          </button>
        ))}
      </div>

      {topTab === 'early' ? (
        <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30">
          <EarlyLeavesTab />
        </div>
      ) : (
        <>
      {/* Pending alert */}
      {(pendingCount ?? 0) > 0 && (
        <div className="bg-warning-container border border-warning/20 rounded-xl px-5 py-3.5 flex items-center gap-3">
          <span className="material-symbols-outlined text-warning">pending_actions</span>
          <p className="text-body-sm text-on-surface">
            {t('leaves.pendingAlert', { count: pendingCount })}
          </p>
        </div>
      )}

      {/* Table */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30">
        {/* Status filter tabs */}
        <div className="flex gap-1 p-3 border-b border-outline-variant/20">
          {['All', 'Pending', 'Approved', 'Rejected'].map((s) => (
            <button
              key={s}
              onClick={() => { setFilter(s); setPage(1) }}
              className={`px-3 py-1.5 rounded-lg text-label-md transition-colors ${
                filter === s
                  ? 'bg-primary-container text-white'
                  : 'text-on-surface-variant hover:bg-surface-container'
              }`}
            >
              {s === 'All' ? t('common.all') : t(`leaves.statuses.${s}`)}
              {s === 'Pending' && (pendingCount ?? 0) > 0 && (
                <span className="ms-1.5 bg-error text-white text-xs px-1.5 py-0.5 rounded-full">{pendingCount}</span>
              )}
            </button>
          ))}
        </div>

        {isLoading ? (
          <div className="py-16 flex justify-center"><LoadingSpinner /></div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-body-sm">
              <thead>
                <tr className="bg-surface-container-low border-b border-outline-variant/30">
                  {[t('leaves.columns.employee'), t('leaves.columns.type'), t('leaves.columns.dates'),
                    t('leaves.columns.days'), t('leaves.columns.reason'), t('leaves.columns.status'),
                    t('leaves.columns.actions')].map((col) => (
                    <th key={col} className="text-start px-4 py-3 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider">
                      {col}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-outline-variant/20">
                {items.length === 0 ? (
                  <tr>
                    <td colSpan={7} className="py-12 text-center text-on-surface-variant">{t('leaves.noRequests')}</td>
                  </tr>
                ) : items.map((req) => (
                  <tr key={req.id} className="hover:bg-surface-container/40 transition-colors">
                    <td className="ps-4 py-4">
                      <div className="flex items-center gap-3">
                        <Avatar name={req.employeeName} size="sm" />
                        <p className="font-medium text-on-surface">{req.employeeName}</p>
                      </div>
                    </td>
                    <td className="px-4 py-4">
                      <span className="badge badge-dept">{req.leaveType.name}</span>
                    </td>
                    <td className="px-4 py-4 text-on-surface-variant">
                      {req.startDate} → {req.endDate}
                    </td>
                    <td className="px-4 py-4">
                      <span className="numeric font-medium text-on-surface">{req.daysRequested}</span>
                    </td>
                    <td className="px-4 py-4 text-on-surface-variant max-w-xs truncate">
                      {req.reason ?? '—'}
                    </td>
                    <td className="px-4 py-4">
                      <LeaveStatusBadge status={req.status} />
                    </td>
                    <td className="px-4 py-4">
                      {canApprove(req) && (
                        <div className="flex gap-1">
                          <button
                            onClick={() => { setSelected(req.id); setAction('approve') }}
                            className="btn-ghost text-success px-2 py-1"
                          >
                            <span className="material-symbols-outlined text-base">check_circle</span>
                          </button>
                          <button
                            onClick={() => { setSelected(req.id); setAction('reject') }}
                            className="btn-ghost text-error px-2 py-1"
                          >
                            <span className="material-symbols-outlined text-base">cancel</span>
                          </button>
                        </div>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* Approve/Reject modal */}
      <Modal
        open={Boolean(selected && action)}
        onClose={() => { setSelected(null); setAction(null); setRejectNote('') }}
        title={action === 'approve' ? t('leaves.modal.approveTitle') : t('leaves.modal.rejectTitle')}
        footer={
          <>
            <button className="btn-secondary" onClick={() => { setSelected(null); setAction(null) }}>
              {t('common.cancel')}
            </button>
            <button
              className={action === 'approve' ? 'btn-primary' : 'btn-danger'}
              onClick={handleConfirm}
              disabled={isPending}
            >
              {isPending ? (
                <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
              ) : action === 'approve' ? t('leaves.approve') : t('leaves.reject')}
            </button>
          </>
        }
      >
        {selectedRequest && (
          <div className="space-y-4">
            <div className="flex items-center gap-3 p-4 bg-surface-container-low rounded-xl">
              <Avatar name={selectedRequest.employeeName} />
              <div>
                <p className="font-semibold text-on-surface">{selectedRequest.employeeName}</p>
                <p className="text-body-sm text-on-surface-variant">
                  {selectedRequest.leaveType.name} · {selectedRequest.daysRequested} days
                </p>
                <p className="text-xs text-on-surface-variant">
                  {selectedRequest.startDate} to {selectedRequest.endDate}
                </p>
              </div>
            </div>
            {action === 'reject' && (
              <div className="space-y-1">
                <label className="text-label-md text-on-surface">{t('leaves.modal.rejectionReason')}</label>
                <textarea
                  value={rejectNote}
                  onChange={(e) => setRejectNote(e.target.value)}
                  rows={3}
                  className="input-field resize-none"
                  placeholder={t('leaves.modal.rejectionPlaceholder')}
                />
              </div>
            )}
          </div>
        )}
      </Modal>
        </>
      )}
    </div>
  )
}
