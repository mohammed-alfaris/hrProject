import React, { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useNavigate } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import { Avatar } from '../../../components/ui/Avatar'
import { EmployeeStatusBadge } from '../../../components/ui/Badge'
import { EmptyState } from '../../../components/ui/EmptyState'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { useDebounce } from '../../../hooks/useDebounce'
import { employeeService } from '../../../services/employees'

const PAGE_SIZE = 10

export function EmployeeDirectoryPage() {
  const { t, i18n } = useTranslation()
  const isAr = i18n.language === 'ar'
  const navigate = useNavigate()
  const [search, setSearch] = useState('')
  const [dept, setDept] = useState('')
  const [page, setPage] = useState(1)

  const q = useDebounce(search)

  const { data, isLoading } = useQuery({
    queryKey: ['employees', { q, dept, page }],
    queryFn: () => employeeService.list({ q: q || undefined, departmentId: dept || undefined, page, pageSize: PAGE_SIZE }),
    placeholderData: (prev) => prev,
  })

  const { data: departments } = useQuery({
    queryKey: ['departments'],
    queryFn: employeeService.getDepartments,
    staleTime: Infinity,
  })

  const total = data?.total ?? 0
  const items = data?.items ?? []
  const totalPages = Math.ceil(total / PAGE_SIZE)

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('employees.title')}
        subtitle={t('employees.subtitle')}
        actions={
          <button onClick={() => navigate('/employees/new')} className="btn-primary">
            <span className="material-symbols-outlined text-base">person_add</span>
            {t('employees.addEmployee')}
          </button>
        }
      />

      {/* Filters */}
      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30">
        <div className="p-4 flex flex-col sm:flex-row gap-3">
          <div className="relative flex-1">
            <span className="absolute start-3 top-1/2 -translate-y-1/2 material-symbols-outlined text-xl text-on-surface-variant">
              search
            </span>
            <input
              type="text"
              value={search}
              onChange={(e) => { setSearch(e.target.value); setPage(1) }}
              className="input-field ps-10"
              placeholder={t('employees.searchPlaceholder')}
            />
          </div>
          <select
            value={dept}
            onChange={(e) => { setDept(e.target.value); setPage(1) }}
            className="input-field w-auto min-w-40"
          >
            <option value="">{t('employees.allDepartments')}</option>
            {(departments ?? []).map((d) => (
              <option key={d.id} value={d.id}>{d.nameEn}</option>
            ))}
          </select>
        </div>

        {/* Table */}
        <div className="overflow-x-auto">
          {isLoading ? (
            <div className="py-16 flex justify-center"><LoadingSpinner /></div>
          ) : (
            <table className="w-full text-body-sm">
              <thead>
                <tr className="bg-surface-container-low border-y border-outline-variant/30">
                  <th className="text-start ps-6 py-3 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider">
                    {t('employees.columns.employeeInfo')}
                  </th>
                  <th className="text-center px-4 py-3 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider">
                    {t('employees.columns.hireDate')}
                  </th>
                  <th className="text-center px-4 py-3 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider">
                    {t('employees.columns.nationalId')}
                  </th>
                  <th className="text-center px-4 py-3 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider hidden md:table-cell">
                    {t('employees.columns.departmentBranch')}
                  </th>
                  <th className="text-center px-4 py-3 text-label-sm text-on-surface-variant font-semibold uppercase tracking-wider">
                    {t('employees.columns.status')}
                  </th>
                  <th className="py-3 pe-4 w-12" />
                </tr>
              </thead>
              <tbody className="divide-y divide-outline-variant/20">
                {items.length === 0 ? (
                  <tr>
                    <td colSpan={6}>
                      <EmptyState icon="search" title={t('common.noResults')} />
                    </td>
                  </tr>
                ) : (
                  items.map((emp) => (
                    <tr
                      key={emp.id}
                      className="hover:bg-surface-container/50 cursor-pointer transition-colors"
                      onClick={() => navigate(`/employees/${emp.id}`)}
                    >
                      <td className="ps-6 py-4">
                        <div className="flex items-center gap-3">
                          <Avatar name={isAr ? `${emp.firstNameAr} ${emp.lastNameAr}` : `${emp.firstNameEn} ${emp.lastNameEn}`} photoUrl={emp.photoUrl} size="md" />
                          <div>
                            <p className="font-medium text-on-surface">
                              {isAr ? `${emp.firstNameAr} ${emp.lastNameAr}` : `${emp.firstNameEn} ${emp.lastNameEn}`}
                            </p>
                            <p className="text-xs text-on-surface-variant">{emp.jobTitle?.name}</p>
                          </div>
                        </div>
                      </td>
                      <td className="px-4 py-4 text-center numeric text-on-surface-variant" dir="ltr">
                        {emp.hireDate ?? '—'}
                      </td>
                      <td className="px-4 py-4 text-center">
                        <span className="numeric text-on-surface">{emp.nationalId}</span>
                      </td>
                      <td className="px-4 py-4 hidden md:table-cell text-center">
                        <div className="flex flex-wrap gap-1.5 justify-center items-center">
                          {emp.department && (
                            <span className="badge badge-dept">{emp.department.name}</span>
                          )}
                          {emp.branch && (
                            <span className="text-xs text-on-surface-variant flex items-center gap-0.5">
                              <span className="material-symbols-outlined text-sm">location_on</span>
                              {emp.branch.name}
                            </span>
                          )}
                        </div>
                      </td>
                      <td className="px-4 py-4 text-center">
                        <EmployeeStatusBadge status={emp.status} />
                      </td>
                      <td className="pe-4 py-4 text-end" onClick={(e) => e.stopPropagation()}>
                        <button
                          className="btn-ghost p-1"
                          onClick={(e) => { e.stopPropagation(); navigate(`/employees/${emp.id}`) }}
                        >
                          <span className="material-symbols-outlined text-xl">more_vert</span>
                        </button>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          )}
        </div>

        {/* Pagination */}
        <div className="px-6 py-4 border-t border-outline-variant/20 flex items-center justify-between text-body-sm text-on-surface-variant">
          <span>
            {t('employees.showing', {
              from: total === 0 ? 0 : (page - 1) * PAGE_SIZE + 1,
              to: Math.min(page * PAGE_SIZE, total),
              total,
            })}
          </span>
          <div className="flex items-center gap-1">
            <button
              disabled={page === 1}
              onClick={() => setPage((p) => p - 1)}
              className="btn-ghost px-2 py-1 disabled:opacity-40"
            >
              <span className="material-symbols-outlined text-xl">chevron_left</span>
            </button>
            {Array.from({ length: Math.min(totalPages, 5) }, (_, i) => i + 1).map((p) => (
              <button
                key={p}
                onClick={() => setPage(p)}
                className={`w-8 h-8 rounded text-sm font-medium transition-colors ${
                  page === p
                    ? 'bg-primary-container text-white'
                    : 'hover:bg-surface-container text-on-surface'
                }`}
              >
                {p}
              </button>
            ))}
            <button
              disabled={page >= totalPages}
              onClick={() => setPage((p) => p + 1)}
              className="btn-ghost px-2 py-1 disabled:opacity-40"
            >
              <span className="material-symbols-outlined text-xl">chevron_right</span>
            </button>
          </div>
        </div>
      </div>
    </div>
  )
}
