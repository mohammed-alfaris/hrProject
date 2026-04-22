import React, { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import { Modal } from '../../../components/ui/Modal'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import {
  departmentService,
  WORK_DAY_FLAGS,
  JORDAN_WORK_DAYS,
} from '../../../services/departments'
import type {
  ApiDepartment,
  ApiJobTitle,
  DeptPayload,
  JobTitlePayload,
} from '../../../services/departments'

const LEVEL_LABELS: Record<number, { en: string; ar: string; color: string }> = {
  1: { en: 'Director / Head',  ar: 'مدير / رئيس',       color: 'bg-primary-container text-white' },
  2: { en: 'Team Leader',      ar: 'قائد فريق',          color: 'bg-secondary-container text-white' },
  3: { en: 'Specialist / Staff', ar: 'متخصص / موظف',     color: 'bg-surface-container text-on-surface' },
  4: { en: 'Junior / Intern',  ar: 'مبتدئ / متدرب',      color: 'bg-outline-variant/40 text-on-surface-variant' },
}

function levelLabel(level: number, lang: string) {
  const l = LEVEL_LABELS[level]
  if (!l) return `Level ${level}`
  return lang === 'ar' ? l.ar : l.en
}

function levelColor(level: number) {
  return LEVEL_LABELS[level]?.color ?? 'bg-outline-variant/40 text-on-surface-variant'
}

function formatWorkDays(mask: number, lang: string) {
  return WORK_DAY_FLAGS
    .filter(d => (mask & d.bit) !== 0)
    .map(d => lang === 'ar' ? d.labelAr : d.labelEn)
    .join(', ')
}

// ── Department form defaults ──────────────────────────────────────────────────

const emptyDept = (): DeptPayload => ({
  nameAr: '', nameEn: '', managerId: null,
  workDays: JORDAN_WORK_DAYS, workStartTime: '08:30', workEndTime: '17:00',
})

const emptyJt = (): JobTitlePayload & { id?: string } => ({
  nameAr: '', nameEn: '', level: 3, reportsToJobTitleId: null,
})

// ── Component ─────────────────────────────────────────────────────────────────

export function DepartmentsPage() {
  const { t, i18n } = useTranslation()
  const lang = i18n.language
  const qc = useQueryClient()

  // Dept modal
  const [deptModal, setDeptModal] = useState(false)
  const [editingDept, setEditingDept] = useState<ApiDepartment | null>(null)
  const [deptForm, setDeptForm] = useState<DeptPayload>(emptyDept())

  // Job title modal
  const [jtModal, setJtModal] = useState(false)
  const [jtDept, setJtDept] = useState<ApiDepartment | null>(null)
  const [jtForm, setJtForm] = useState<JobTitlePayload & { id?: string }>(emptyJt())

  // Expanded departments (show job titles)
  const [expanded, setExpanded] = useState<Set<string>>(new Set())

  const { data: depts = [], isLoading } = useQuery({
    queryKey: ['departments'],
    queryFn: departmentService.list,
  })

  const createDeptMutation = useMutation({
    mutationFn: (data: DeptPayload) => departmentService.create(data),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['departments'] }); setDeptModal(false) },
  })
  const updateDeptMutation = useMutation({
    mutationFn: ({ id, data }: { id: string; data: DeptPayload }) => departmentService.update(id, data),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['departments'] }); setDeptModal(false) },
  })
  const deleteDeptMutation = useMutation({
    mutationFn: (id: string) => departmentService.delete(id),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['departments'] }),
  })

  const addJtMutation = useMutation({
    mutationFn: ({ deptId, data }: { deptId: string; data: JobTitlePayload }) =>
      departmentService.addJobTitle(deptId, data),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['departments'] }); setJtModal(false) },
  })
  const updateJtMutation = useMutation({
    mutationFn: ({ deptId, jtId, data }: { deptId: string; jtId: string; data: JobTitlePayload }) =>
      departmentService.updateJobTitle(deptId, jtId, data),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['departments'] }); setJtModal(false) },
  })
  const deleteJtMutation = useMutation({
    mutationFn: ({ deptId, jtId }: { deptId: string; jtId: string }) =>
      departmentService.deleteJobTitle(deptId, jtId),
    onSuccess: () => qc.invalidateQueries({ queryKey: ['departments'] }),
  })

  // ── Handlers ─────────────────────────────────────────────────────────────────

  function openAddDept() {
    setEditingDept(null)
    setDeptForm(emptyDept())
    setDeptModal(true)
  }

  // normalize "HH:mm:ss" → "HH:mm" so <input type="time"> accepts it
  function normalizeTime(t: string | null): string | null {
    if (!t) return null
    const m = t.match(/^(\d{2}:\d{2})/)
    return m ? m[1] : t
  }

  async function openEditDept(d: ApiDepartment) {
    setEditingDept(d)
    // fetch the freshest record — avoids stale React Query cache missing fields
    try {
      const fresh = await departmentService.get(d.id)
      setDeptForm({
        nameAr: fresh.nameAr, nameEn: fresh.nameEn, managerId: fresh.managerId,
        workDays: fresh.workDays ?? 0,
        workStartTime: normalizeTime(fresh.workStartTime),
        workEndTime: normalizeTime(fresh.workEndTime),
      })
    } catch {
      setDeptForm({
        nameAr: d.nameAr, nameEn: d.nameEn, managerId: d.managerId,
        workDays: d.workDays ?? 0,
        workStartTime: normalizeTime(d.workStartTime),
        workEndTime: normalizeTime(d.workEndTime),
      })
    }
    setDeptModal(true)
  }

  function saveDept() {
    if (editingDept) updateDeptMutation.mutate({ id: editingDept.id, data: deptForm })
    else createDeptMutation.mutate(deptForm)
  }

  function toggleDay(bit: number) {
    setDeptForm(f => ({ ...f, workDays: f.workDays ^ bit }))
  }

  function openAddJt(dept: ApiDepartment) {
    setJtDept(dept)
    setJtForm(emptyJt())
    setJtModal(true)
  }

  function openEditJt(dept: ApiDepartment, jt: ApiJobTitle) {
    setJtDept(dept)
    setJtForm({ id: jt.id, nameAr: jt.nameAr, nameEn: jt.nameEn, level: jt.level, reportsToJobTitleId: jt.reportsToJobTitleId })
    setJtModal(true)
  }

  function saveJt() {
    if (!jtDept) return
    const { id, ...data } = jtForm
    if (id) updateJtMutation.mutate({ deptId: jtDept.id, jtId: id, data })
    else addJtMutation.mutate({ deptId: jtDept.id, data })
  }

  function toggleExpand(id: string) {
    setExpanded(prev => {
      const s = new Set(prev)
      s.has(id) ? s.delete(id) : s.add(id)
      return s
    })
  }

  if (isLoading) return <div className="flex justify-center py-24"><LoadingSpinner /></div>

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('departments.title')}
        subtitle={t('departments.subtitle', { count: depts.length })}
        actions={
          <button className="btn-primary" onClick={openAddDept}>
            <span className="material-symbols-outlined text-base">add</span>
            {t('departments.add')}
          </button>
        }
      />

      {/* Department cards */}
      <div className="space-y-4">
        {depts.length === 0 ? (
          <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 py-16 text-center text-on-surface-variant">
            <span className="material-symbols-outlined text-5xl mb-3 block">corporate_fare</span>
            {t('departments.empty')}
          </div>
        ) : depts.map(dept => (
          <div key={dept.id} className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 overflow-hidden">
            {/* Header row */}
            <div className="px-5 py-4 flex items-start gap-4">
              <div className="w-10 h-10 rounded-xl bg-primary-container flex items-center justify-center flex-shrink-0">
                <span className="material-symbols-outlined text-white text-lg">corporate_fare</span>
              </div>

              <div className="flex-1 min-w-0">
                <div className="flex items-center gap-2 flex-wrap">
                  <h3 className="font-semibold text-on-surface text-body-lg">
                    {lang === 'ar' ? dept.nameAr : dept.nameEn}
                  </h3>
                  <span className="text-xs text-on-surface-variant">
                    {lang === 'ar' ? dept.nameEn : dept.nameAr}
                  </span>
                  <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-xs bg-surface-container text-on-surface-variant">
                    <span className="material-symbols-outlined text-xs">group</span>
                    {dept.employeeCount} {t('departments.employees')}
                  </span>
                </div>

                {/* Work schedule */}
                <div className="mt-1.5 flex flex-wrap gap-3 text-body-sm text-on-surface-variant">
                  {dept.workStartTime && dept.workEndTime && (
                    <span className="inline-flex items-center gap-1">
                      <span className="material-symbols-outlined text-sm">schedule</span>
                      {dept.workStartTime} – {dept.workEndTime}
                    </span>
                  )}
                  {dept.workDays > 0 && (
                    <span className="inline-flex items-center gap-1">
                      <span className="material-symbols-outlined text-sm">calendar_today</span>
                      {formatWorkDays(dept.workDays, lang)}
                    </span>
                  )}
                </div>
              </div>

              {/* Actions */}
              <div className="flex items-center gap-1 flex-shrink-0">
                <button
                  className="btn-ghost px-2 py-1.5 text-sm"
                  onClick={() => openAddJt(dept)}
                  title={t('departments.addJobTitle')}
                >
                  <span className="material-symbols-outlined text-base">add_circle</span>
                </button>
                <button className="btn-ghost px-2 py-1.5 text-sm" onClick={() => openEditDept(dept)}>
                  <span className="material-symbols-outlined text-base">edit</span>
                </button>
                <button
                  className="btn-ghost px-2 py-1.5 text-sm text-error hover:bg-error/10"
                  onClick={() => {
                    if (dept.employeeCount > 0) {
                      alert(t('departments.deleteBlockedMsg', { count: dept.employeeCount }))
                      return
                    }
                    if (confirm(t('departments.deleteConfirm', { name: lang === 'ar' ? dept.nameAr : dept.nameEn })))
                      deleteDeptMutation.mutate(dept.id)
                  }}
                >
                  <span className="material-symbols-outlined text-base">delete</span>
                </button>
                <button
                  className="btn-ghost px-2 py-1.5 text-sm"
                  onClick={() => toggleExpand(dept.id)}
                  title={t('departments.jobTitles')}
                >
                  <span className="material-symbols-outlined text-base transition-transform duration-200"
                    style={{ transform: expanded.has(dept.id) ? 'rotate(180deg)' : 'none' }}>
                    expand_more
                  </span>
                </button>
              </div>
            </div>

            {/* Job titles hierarchy — collapsible */}
            {expanded.has(dept.id) && (
              <div className="border-t border-outline-variant/20 px-5 py-4">
                <div className="flex items-center justify-between mb-3">
                  <p className="text-label-md font-semibold text-on-surface-variant uppercase tracking-wide">
                    {t('departments.jobTitles')} ({dept.jobTitles.length})
                  </p>
                  <button className="btn-ghost text-sm px-2 py-1" onClick={() => openAddJt(dept)}>
                    <span className="material-symbols-outlined text-sm">add</span>
                    {t('departments.addJobTitle')}
                  </button>
                </div>

                {dept.jobTitles.length === 0 ? (
                  <p className="text-body-sm text-on-surface-variant py-3 text-center">
                    {t('departments.noJobTitles')}
                  </p>
                ) : (
                  <div className="space-y-2">
                    {/* Group by level */}
                    {[1, 2, 3, 4].map(lvl => {
                      const titles = dept.jobTitles.filter(j => j.level === lvl)
                      if (titles.length === 0) return null
                      return (
                        <div key={lvl} className="flex items-start gap-3">
                          <div className="flex-shrink-0 pt-1.5" style={{ paddingInlineStart: `${(lvl - 1) * 20}px` }}>
                            <span className={`inline-block px-2.5 py-0.5 rounded-full text-label-sm ${levelColor(lvl)}`}>
                              {levelLabel(lvl, lang)}
                            </span>
                          </div>
                          <div className="flex flex-wrap gap-2 flex-1">
                            {titles.map(jt => (
                              <div key={jt.id}
                                className="inline-flex items-center gap-2 px-3 py-1.5 rounded-lg border border-outline-variant/30 bg-surface-container-low text-body-sm"
                              >
                                <span className="font-medium text-on-surface">
                                  {lang === 'ar' ? jt.nameAr : jt.nameEn}
                                </span>
                                {jt.employeeCount > 0 && (
                                  <span className="text-xs text-on-surface-variant">×{jt.employeeCount}</span>
                                )}
                                <button
                                  className="text-on-surface-variant hover:text-primary"
                                  onClick={() => openEditJt(dept, jt)}
                                >
                                  <span className="material-symbols-outlined text-sm">edit</span>
                                </button>
                                <button
                                  className="text-on-surface-variant hover:text-error"
                                  onClick={() => {
                                    if (jt.employeeCount > 0) {
                                      alert(t('departments.jtDeleteBlocked', { count: jt.employeeCount })); return
                                    }
                                    if (confirm(t('departments.jtDeleteConfirm')))
                                      deleteJtMutation.mutate({ deptId: dept.id, jtId: jt.id })
                                  }}
                                >
                                  <span className="material-symbols-outlined text-sm">close</span>
                                </button>
                              </div>
                            ))}
                          </div>
                        </div>
                      )
                    })}
                    {/* Any levels beyond 4 */}
                    {dept.jobTitles.filter(j => j.level > 4).map(jt => (
                      <div key={jt.id} className="inline-flex items-center gap-2 px-3 py-1.5 rounded-lg border border-outline-variant/30 text-body-sm">
                        <span className="text-xs px-2 py-0.5 rounded-full bg-outline-variant/30 text-on-surface-variant">
                          L{jt.level}
                        </span>
                        <span>{lang === 'ar' ? jt.nameAr : jt.nameEn}</span>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            )}
          </div>
        ))}
      </div>

      {/* ── Department Add/Edit Modal ───────────────────────────────────────── */}
      <Modal
        open={deptModal}
        onClose={() => setDeptModal(false)}
        title={editingDept ? t('departments.editDept') : t('departments.addDept')}
        footer={
          <>
            <button className="btn-secondary" onClick={() => setDeptModal(false)}>
              {t('common.cancel')}
            </button>
            <button
              className="btn-primary"
              onClick={saveDept}
              disabled={createDeptMutation.isPending || updateDeptMutation.isPending || !deptForm.nameEn || !deptForm.nameAr}
            >
              {(createDeptMutation.isPending || updateDeptMutation.isPending) ? (
                <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
              ) : (
                <span className="material-symbols-outlined text-base">save</span>
              )}
              {t('common.save')}
            </button>
          </>
        }
      >
        <div className="space-y-4">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="text-label-md text-on-surface block mb-1">{t('departments.nameAr')}</label>
              <input
                className="input-field" dir="rtl"
                value={deptForm.nameAr}
                onChange={e => setDeptForm(f => ({ ...f, nameAr: e.target.value }))}
                placeholder="مثال: تقنية المعلومات"
              />
            </div>
            <div>
              <label className="text-label-md text-on-surface block mb-1">{t('departments.nameEn')}</label>
              <input
                className="input-field"
                value={deptForm.nameEn}
                onChange={e => setDeptForm(f => ({ ...f, nameEn: e.target.value }))}
                placeholder="e.g. Information Technology"
              />
            </div>
          </div>

          {/* Work hours */}
          <div>
            <label className="text-label-md text-on-surface block mb-2">{t('departments.workHours')}</label>
            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="text-label-sm text-on-surface-variant block mb-1">{t('departments.startTime')}</label>
                <input
                  type="time" className="input-field"
                  value={deptForm.workStartTime ?? ''}
                  onChange={e => setDeptForm(f => ({ ...f, workStartTime: e.target.value || null }))}
                />
              </div>
              <div>
                <label className="text-label-sm text-on-surface-variant block mb-1">{t('departments.endTime')}</label>
                <input
                  type="time" className="input-field"
                  value={deptForm.workEndTime ?? ''}
                  onChange={e => setDeptForm(f => ({ ...f, workEndTime: e.target.value || null }))}
                />
              </div>
            </div>
          </div>

          {/* Work days */}
          <div>
            <label className="text-label-md text-on-surface block mb-2">{t('departments.workDays')}</label>
            <div className="flex flex-wrap gap-2">
              {WORK_DAY_FLAGS.map(({ bit, labelEn, labelAr }) => {
                const active = (deptForm.workDays & bit) !== 0
                return (
                  <button
                    key={bit} type="button"
                    onClick={() => toggleDay(bit)}
                    className={`px-3 py-1.5 rounded-lg text-label-md border transition-colors ${
                      active
                        ? 'bg-primary-container text-white border-primary'
                        : 'bg-surface-container text-on-surface-variant border-outline-variant/40 hover:bg-surface-container-high'
                    }`}
                  >
                    {lang === 'ar' ? labelAr : labelEn}
                  </button>
                )
              })}
            </div>
          </div>
        </div>
      </Modal>

      {/* ── Job Title Add/Edit Modal ────────────────────────────────────────── */}
      <Modal
        open={jtModal}
        onClose={() => setJtModal(false)}
        title={jtForm.id ? t('departments.editJobTitle') : t('departments.addJobTitle')}
        footer={
          <>
            <button className="btn-secondary" onClick={() => setJtModal(false)}>
              {t('common.cancel')}
            </button>
            <button
              className="btn-primary"
              onClick={saveJt}
              disabled={addJtMutation.isPending || updateJtMutation.isPending || !jtForm.nameEn || !jtForm.nameAr}
            >
              {(addJtMutation.isPending || updateJtMutation.isPending) ? (
                <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
              ) : (
                <span className="material-symbols-outlined text-base">save</span>
              )}
              {t('common.save')}
            </button>
          </>
        }
      >
        <div className="space-y-4">
          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className="text-label-md text-on-surface block mb-1">{t('departments.nameAr')}</label>
              <input
                className="input-field" dir="rtl"
                value={jtForm.nameAr}
                onChange={e => setJtForm(f => ({ ...f, nameAr: e.target.value }))}
                placeholder="مثال: مطور برمجيات"
              />
            </div>
            <div>
              <label className="text-label-md text-on-surface block mb-1">{t('departments.nameEn')}</label>
              <input
                className="input-field"
                value={jtForm.nameEn}
                onChange={e => setJtForm(f => ({ ...f, nameEn: e.target.value }))}
                placeholder="e.g. Software Developer"
              />
            </div>
          </div>

          {/* Level */}
          <div>
            <label className="text-label-md text-on-surface block mb-2">{t('departments.level')}</label>
            <div className="grid grid-cols-2 gap-2">
              {Object.entries(LEVEL_LABELS).map(([lvl, info]) => (
                <button
                  key={lvl} type="button"
                  onClick={() => setJtForm(f => ({ ...f, level: +lvl }))}
                  className={`flex items-center gap-2 px-3 py-2 rounded-lg border text-body-sm transition-colors text-start ${
                    jtForm.level === +lvl
                      ? 'border-primary bg-primary-container/10'
                      : 'border-outline-variant/40 hover:bg-surface-container'
                  }`}
                >
                  <span className={`w-2 h-2 rounded-full ${info.color.split(' ')[0]}`} />
                  <span className={jtForm.level === +lvl ? 'font-medium' : ''}>
                    {lang === 'ar' ? info.ar : info.en}
                  </span>
                </button>
              ))}
            </div>
          </div>

          {/* Reports to */}
          <div>
            <label className="text-label-md text-on-surface block mb-1">{t('departments.reportsTo')}</label>
            <select
              className="input-field"
              value={jtForm.reportsToJobTitleId ?? ''}
              onChange={e => setJtForm(f => ({ ...f, reportsToJobTitleId: e.target.value || null }))}
            >
              <option value="">{t('departments.noReportsTo')}</option>
              {jtDept?.jobTitles
                .filter(j => j.id !== jtForm.id)
                .map(j => (
                  <option key={j.id} value={j.id}>
                    {lang === 'ar' ? j.nameAr : j.nameEn}
                  </option>
                ))}
            </select>
          </div>
        </div>
      </Modal>
    </div>
  )
}
