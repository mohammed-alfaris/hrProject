import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { usersService, type ApiAppUser } from '../../../services/users'
import { employeeService } from '../../../services/employees'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'

const ROLES = ['SuperAdmin', 'HRAdmin', 'Manager', 'Employee'] as const

export function UsersPage() {
  const { t, i18n } = useTranslation()
  const isAr = i18n.language?.startsWith('ar')
  const qc = useQueryClient()

  const [search, setSearch] = useState('')
  const [roleFilter, setRoleFilter] = useState<string>('')

  const { data, isLoading } = useQuery({
    queryKey: ['users', search, roleFilter],
    queryFn: () => usersService.list({ q: search || undefined, role: roleFilter || undefined, pageSize: 200 }),
  })

  const { data: employees } = useQuery({
    queryKey: ['employees', 'all-for-users'],
    queryFn: () => employeeService.list({ pageSize: 500 }),
  })

  const [openCreate, setOpenCreate] = useState(false)
  const [editing, setEditing] = useState<ApiAppUser | null>(null)
  const [resetting, setResetting] = useState<ApiAppUser | null>(null)
  const [flash, setFlash] = useState<string | null>(null)

  const showFlash = (msg: string) => {
    setFlash(msg)
    setTimeout(() => setFlash(null), 3000)
  }

  const unlockMut = useMutation({
    mutationFn: (id: string) => usersService.unlock(id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['users'] })
      showFlash(t('users.unlocked'))
    },
  })

  const deactivateMut = useMutation({
    mutationFn: (id: string) => usersService.deactivate(id),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['users'] })
      showFlash(t('users.deactivated'))
    },
  })

  return (
    <div className="p-6 space-y-4">
      <header className="flex items-center justify-between flex-wrap gap-3">
        <div>
          <h1 className="text-h2 text-on-surface">{t('users.title')}</h1>
          <p className="text-body-sm text-on-surface-variant">{t('users.subtitle')}</p>
        </div>
        <button
          onClick={() => setOpenCreate(true)}
          className="btn-primary inline-flex items-center gap-2 px-4 py-2.5 rounded-lg"
        >
          <span className="material-symbols-outlined text-base">person_add</span>
          {t('users.addUser')}
        </button>
      </header>

      {flash && (
        <div className="px-4 py-2 rounded-md bg-success/10 text-success text-label-md flex items-center gap-2">
          <span className="material-symbols-outlined text-base">check_circle</span>
          {flash}
        </div>
      )}

      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-4 flex flex-wrap gap-3 items-end">
        <div className="flex-1 min-w-48">
          <label className="block text-label-md text-on-surface-variant mb-1.5">{t('common.search')}</label>
          <input
            type="text"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t('users.searchPlaceholder')}
            className="w-full bg-surface-container-low border border-outline-variant/40 rounded-lg px-3 py-2 text-body-sm focus:outline-none focus:ring-2 focus:ring-primary/30"
          />
        </div>
        <div>
          <label className="block text-label-md text-on-surface-variant mb-1.5">{t('users.role')}</label>
          <select
            value={roleFilter}
            onChange={(e) => setRoleFilter(e.target.value)}
            className="bg-surface-container-low border border-outline-variant/40 rounded-lg px-3 py-2 text-body-sm focus:outline-none focus:ring-2 focus:ring-primary/30"
          >
            <option value="">{t('users.allRoles')}</option>
            {ROLES.map((r) => (
              <option key={r} value={r}>{t(`users.roles.${r}`)}</option>
            ))}
          </select>
        </div>
      </div>

      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30">
        {isLoading ? (
          <div className="py-16 flex justify-center"><LoadingSpinner /></div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-body-sm">
              <thead>
                <tr className="bg-surface-container-low border-b border-outline-variant/30">
                  {[t('users.username'), t('users.email'), t('users.role'), t('users.linkedEmployee'), t('users.status'), t('users.lastLogin'), t('common.actions')].map((c) => (
                    <th key={c} className="text-center px-4 py-3 text-label-sm text-on-surface-variant font-semibold uppercase">{c}</th>
                  ))}
                </tr>
              </thead>
              <tbody className="divide-y divide-outline-variant/20">
                {!data?.items.length ? (
                  <tr><td colSpan={7} className="py-12 text-center text-on-surface-variant">{t('users.empty')}</td></tr>
                ) : data.items.map((u) => {
                  const locked = u.lockedUntil && new Date(u.lockedUntil) > new Date()
                  return (
                    <tr key={u.id} className="hover:bg-surface-container/40 transition-colors">
                      <td className="px-4 py-3 text-center font-medium text-on-surface">{u.username}</td>
                      <td className="px-4 py-3 text-center text-on-surface-variant numeric" dir="ltr">{u.email}</td>
                      <td className="px-4 py-3 text-center">
                        <span className="px-2.5 py-1 rounded-full text-label-sm bg-primary/10 text-primary">
                          {t(`users.roles.${u.role}`)}
                        </span>
                      </td>
                      <td className="px-4 py-3 text-center text-on-surface-variant">{u.employeeName ?? '—'}</td>
                      <td className="px-4 py-3 text-center">
                        {!u.isActive ? (
                          <span className="px-2.5 py-1 rounded-full text-label-sm bg-error/10 text-error">{t('users.inactive')}</span>
                        ) : locked ? (
                          <span className="px-2.5 py-1 rounded-full text-label-sm bg-warning/10 text-warning">{t('users.locked')}</span>
                        ) : (
                          <span className="px-2.5 py-1 rounded-full text-label-sm bg-success/10 text-success">{t('users.active')}</span>
                        )}
                      </td>
                      <td className="px-4 py-3 text-center text-on-surface-variant numeric" dir="ltr">
                        {u.lastLoginAt ? new Date(u.lastLoginAt).toLocaleString(isAr ? 'ar' : 'en') : '—'}
                      </td>
                      <td className="px-4 py-3 text-center">
                        <div className="flex items-center justify-center gap-1.5">
                          <button onClick={() => setEditing(u)} title={t('common.edit')} className="p-1.5 rounded hover:bg-surface-container">
                            <span className="material-symbols-outlined text-base">edit</span>
                          </button>
                          <button onClick={() => setResetting(u)} title={t('users.resetPassword')} className="p-1.5 rounded hover:bg-surface-container">
                            <span className="material-symbols-outlined text-base">key</span>
                          </button>
                          {locked && (
                            <button onClick={() => unlockMut.mutate(u.id)} title={t('users.unlock')} className="p-1.5 rounded hover:bg-surface-container">
                              <span className="material-symbols-outlined text-base">lock_open</span>
                            </button>
                          )}
                          {u.isActive && (
                            <button onClick={() => {
                              if (window.confirm(t('users.confirmDeactivate'))) deactivateMut.mutate(u.id)
                            }} title={t('users.deactivate')} className="p-1.5 rounded hover:bg-error/10 text-error">
                              <span className="material-symbols-outlined text-base">block</span>
                            </button>
                          )}
                        </div>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {openCreate && (
        <CreateUserModal
          onClose={() => setOpenCreate(false)}
          employees={employees?.items ?? []}
          onSuccess={() => { qc.invalidateQueries({ queryKey: ['users'] }); showFlash(t('users.created')) }}
        />
      )}
      {editing && (
        <EditUserModal
          user={editing}
          employees={employees?.items ?? []}
          onClose={() => setEditing(null)}
          onSuccess={() => { qc.invalidateQueries({ queryKey: ['users'] }); showFlash(t('users.updated')) }}
        />
      )}
      {resetting && (
        <ResetPasswordModal
          user={resetting}
          onClose={() => setResetting(null)}
          onSuccess={() => { qc.invalidateQueries({ queryKey: ['users'] }); showFlash(t('users.passwordReset')) }}
        />
      )}
    </div>
  )
}

function CreateUserModal({ onClose, employees, onSuccess }: { onClose: () => void; employees: any[]; onSuccess: () => void }) {
  const { t } = useTranslation()
  const [username, setUsername] = useState('')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [role, setRole] = useState('Employee')
  const [employeeId, setEmployeeId] = useState('')
  const [error, setError] = useState<string | null>(null)

  const mut = useMutation({
    mutationFn: () => usersService.create({ username, email, password, role, employeeId: employeeId || null }),
    onSuccess: () => { onSuccess(); onClose() },
    onError: (err: any) => setError(err?.response?.data?.error ?? 'Error'),
  })

  return (
    <Modal title={t('users.addUser')} onClose={onClose}>
      <div className="space-y-3">
        <Field label={t('users.username') + ' *'}>
          <input value={username} onChange={(e) => setUsername(e.target.value)} className="input-field" />
        </Field>
        <Field label={t('users.email') + ' *'}>
          <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} className="input-field" />
        </Field>
        <Field label={t('users.password') + ' *'}>
          <input type="password" value={password} onChange={(e) => setPassword(e.target.value)} className="input-field" />
          <p className="text-label-sm text-on-surface-variant mt-1">{t('users.passwordPolicy')}</p>
        </Field>
        <Field label={t('users.role') + ' *'}>
          <select value={role} onChange={(e) => setRole(e.target.value)} className="input-field">
            {ROLES.map((r) => <option key={r} value={r}>{t(`users.roles.${r}`)}</option>)}
          </select>
        </Field>
        <Field label={t('users.linkedEmployee')}>
          <select value={employeeId} onChange={(e) => setEmployeeId(e.target.value)} className="input-field">
            <option value="">{t('users.noLinkedEmployee')}</option>
            {employees.map((e) => <option key={e.id} value={e.id}>{e.displayName ?? `${e.firstNameEn} ${e.lastNameEn}`}</option>)}
          </select>
        </Field>
        {error && <p className="text-error text-label-md">{error}</p>}
      </div>
      <div className="flex justify-end gap-2 mt-5">
        <button onClick={onClose} className="px-4 py-2 rounded-lg border border-outline-variant/40">{t('common.cancel')}</button>
        <button onClick={() => mut.mutate()} disabled={mut.isPending} className="btn-primary px-4 py-2 rounded-lg">
          {mut.isPending ? t('common.saving') : t('common.save')}
        </button>
      </div>
    </Modal>
  )
}

function EditUserModal({ user, employees, onClose, onSuccess }: { user: ApiAppUser; employees: any[]; onClose: () => void; onSuccess: () => void }) {
  const { t } = useTranslation()
  const [email, setEmail] = useState(user.email)
  const [role, setRole] = useState(user.role)
  const [isActive, setIsActive] = useState(user.isActive)
  const [employeeId, setEmployeeId] = useState(user.employeeId ?? '')
  const [error, setError] = useState<string | null>(null)

  const mut = useMutation({
    mutationFn: () => usersService.update(user.id, { email, role, isActive, employeeId: employeeId || null }),
    onSuccess: () => { onSuccess(); onClose() },
    onError: (err: any) => setError(err?.response?.data?.error ?? 'Error'),
  })

  return (
    <Modal title={`${t('common.edit')}: ${user.username}`} onClose={onClose}>
      <div className="space-y-3">
        <Field label={t('users.email')}>
          <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} className="input-field" />
        </Field>
        <Field label={t('users.role')}>
          <select value={role} onChange={(e) => setRole(e.target.value as any)} className="input-field">
            {ROLES.map((r) => <option key={r} value={r}>{t(`users.roles.${r}`)}</option>)}
          </select>
        </Field>
        <Field label={t('users.linkedEmployee')}>
          <select value={employeeId} onChange={(e) => setEmployeeId(e.target.value)} className="input-field">
            <option value="">{t('users.noLinkedEmployee')}</option>
            {employees.map((e) => <option key={e.id} value={e.id}>{e.displayName ?? `${e.firstNameEn} ${e.lastNameEn}`}</option>)}
          </select>
        </Field>
        <label className="flex items-center gap-2 text-label-md">
          <input type="checkbox" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} className="w-4 h-4" />
          {t('users.activeAccount')}
        </label>
        {error && <p className="text-error text-label-md">{error}</p>}
      </div>
      <div className="flex justify-end gap-2 mt-5">
        <button onClick={onClose} className="px-4 py-2 rounded-lg border border-outline-variant/40">{t('common.cancel')}</button>
        <button onClick={() => mut.mutate()} disabled={mut.isPending} className="btn-primary px-4 py-2 rounded-lg">
          {mut.isPending ? t('common.saving') : t('common.save')}
        </button>
      </div>
    </Modal>
  )
}

function ResetPasswordModal({ user, onClose, onSuccess }: { user: ApiAppUser; onClose: () => void; onSuccess: () => void }) {
  const { t } = useTranslation()
  const [newPassword, setNewPassword] = useState('')
  const [error, setError] = useState<string | null>(null)

  const mut = useMutation({
    mutationFn: () => usersService.resetPassword(user.id, newPassword),
    onSuccess: () => { onSuccess(); onClose() },
    onError: (err: any) => setError(err?.response?.data?.error ?? 'Error'),
  })

  return (
    <Modal title={`${t('users.resetPassword')}: ${user.username}`} onClose={onClose}>
      <Field label={t('users.newPassword')}>
        <input type="password" value={newPassword} onChange={(e) => setNewPassword(e.target.value)} className="input-field" />
        <p className="text-label-sm text-on-surface-variant mt-1">{t('users.passwordPolicy')}</p>
      </Field>
      {error && <p className="text-error text-label-md mt-2">{error}</p>}
      <div className="flex justify-end gap-2 mt-5">
        <button onClick={onClose} className="px-4 py-2 rounded-lg border border-outline-variant/40">{t('common.cancel')}</button>
        <button onClick={() => mut.mutate()} disabled={mut.isPending} className="btn-primary px-4 py-2 rounded-lg">
          {mut.isPending ? t('common.saving') : t('users.resetPassword')}
        </button>
      </div>
    </Modal>
  )
}

function Modal({ title, onClose, children }: { title: string; onClose: () => void; children: React.ReactNode }) {
  return (
    <div className="fixed inset-0 bg-black/40 flex items-center justify-center z-50 p-4" onClick={onClose}>
      <div className="bg-white rounded-xl shadow-level-3 max-w-md w-full p-6" onClick={(e) => e.stopPropagation()}>
        <header className="flex items-center justify-between mb-4">
          <h2 className="text-h3 text-on-surface">{title}</h2>
          <button onClick={onClose} className="p-1 rounded hover:bg-surface-container">
            <span className="material-symbols-outlined text-on-surface-variant">close</span>
          </button>
        </header>
        {children}
      </div>
    </div>
  )
}

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <label className="block">
      <span className="block text-label-md text-on-surface-variant mb-1">{label}</span>
      {children}
    </label>
  )
}
