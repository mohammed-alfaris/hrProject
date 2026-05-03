import React, { useState, useEffect } from 'react'
import { useNavigate, useParams } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { employeeService } from '../../../services/employees'
import { calcSscEmployee, calcMonthlyIncomeTax } from '../../../lib/jordanCalc'
import { useUiStore } from '../../../store/uiStore'

const TABS_ADD = ['personal', 'contract', 'salary'] as const
const TABS_EDIT = ['personal'] as const
type Tab = 'personal' | 'contract' | 'salary'

// Form context — lets the module-scope Field component read `form` and `setField`
// without prop-drilling through 20+ call sites. Field MUST live at module scope so
// React doesn't unmount/remount its <input> on every keystroke (which kills focus).
type FormCtx = {
  form: Record<string, any>
  setField: (k: string, v: string | boolean) => void
}
const FormContext = React.createContext<FormCtx | null>(null)

function Field({
  label, name, type = 'text', required = false, children,
}: {
  label: string; name: string; type?: string; required?: boolean; children?: React.ReactNode
}) {
  const ctx = React.useContext(FormContext)
  if (!ctx) throw new Error('Field must be used inside FormContext.Provider')
  return (
    <div className="space-y-1">
      <label className="text-label-md text-on-surface">
        {label} {required && <span className="text-error">*</span>}
      </label>
      {children ?? (
        <input
          type={type}
          value={(ctx.form as Record<string, string>)[name] ?? ''}
          onChange={(e) => ctx.setField(name, e.target.value)}
          className="input-field"
          required={required}
        />
      )}
    </div>
  )
}

export function EmployeeFormPage() {
  const { id } = useParams()
  const navigate = useNavigate()
  const { t } = useTranslation()
  const qc = useQueryClient()
  const { language } = useUiStore()
  const isEdit = Boolean(id)

  const TABS = (isEdit ? TABS_EDIT : TABS_ADD) as readonly Tab[]
  const [tab, setTab] = useState<Tab>('personal')
  const [saveError, setSaveError] = useState<string | null>(null)

  const [form, setForm] = useState({
    firstNameEn: '', lastNameEn: '', firstNameAr: '', lastNameAr: '',
    nationalId: '', sscNumber: '', email: '', phone: '',
    birthDate: '', gender: '', maritalStatus: '', isSpouseWorking: false,
    addressLine: '', city: '',
    emergencyContactName: '', emergencyContactPhone: '',
    bankName: '', bankIban: '',
    nationalIdExpiry: '', passportNumber: '', passportExpiry: '',
    departmentId: '', jobTitleId: '', branchId: '', managerId: '',
    hireDate: '', isSscExempt: false,
    contractType: 'Unlimited', contractEndDate: '',
    basicSalary: '', housingAllowance: '', transportAllowance: '',
  })

  const setField = (k: string, v: string | boolean) => setForm((f) => ({ ...f, [k]: v }))

  // Real API data
  const { data: departments = [] } = useQuery({
    queryKey: ['departments'],
    queryFn: employeeService.getDepartments,
  })

  const { data: branches = [] } = useQuery({
    queryKey: ['branches'],
    queryFn: employeeService.getBranches,
  })

  // For the optional manager dropdown — list active employees so HR can pick a supervisor.
  const { data: peopleResp } = useQuery({
    queryKey: ['employees', 'all'],
    queryFn: () => employeeService.list({ pageSize: 500, status: 'Active' }),
  })
  // Manager must be in the same department; without a department selected, the dropdown is empty.
  const managerCandidates = (peopleResp?.items ?? []).filter((e) =>
    e.id !== id && form.departmentId !== '' && e.department?.id === form.departmentId
  )

  const { data: employee, isLoading: empLoading } = useQuery({
    queryKey: ['employee', id],
    queryFn: () => employeeService.get(id!),
    enabled: isEdit,
  })

  // Pre-fill form from fetched employee
  useEffect(() => {
    if (!employee) return
    setForm((f) => ({
      ...f,
      firstNameEn: employee.firstNameEn ?? '',
      lastNameEn: employee.lastNameEn ?? '',
      firstNameAr: employee.firstNameAr ?? '',
      lastNameAr: employee.lastNameAr ?? '',
      nationalId: employee.nationalId ?? '',
      sscNumber: employee.sscNumber ?? '',
      email: employee.email ?? '',
      phone: employee.phone ?? '',
      birthDate: employee.birthDate ?? '',
      gender: employee.gender ?? '',
      maritalStatus: employee.maritalStatus ?? '',
      isSpouseWorking: employee.isSpouseWorking ?? false,
      addressLine: employee.addressLine ?? '',
      city: employee.city ?? '',
      emergencyContactName: employee.emergencyContactName ?? '',
      emergencyContactPhone: employee.emergencyContactPhone ?? '',
      bankName: employee.bankName ?? '',
      bankIban: employee.bankIban ?? '',
      nationalIdExpiry: employee.nationalIdExpiry ?? '',
      passportNumber: employee.passportNumber ?? '',
      passportExpiry: employee.passportExpiry ?? '',
      departmentId: employee.department?.id ?? '',
      jobTitleId: employee.jobTitle?.id ?? '',
      branchId: employee.branch?.id ?? '',
      managerId: employee.managerId ?? '',
      hireDate: employee.hireDate ?? '',
      isSscExempt: employee.isSscExempt,
    }))
  }, [employee])

  const selectedDept = departments.find((d) => d.id === form.departmentId)
  const jobTitles = selectedDept?.jobTitles ?? []

  const basic = parseFloat(form.basicSalary) || 0
  const housing = parseFloat(form.housingAllowance) || 0
  const transport = parseFloat(form.transportAllowance) || 0
  const gross = basic + housing + transport
  const ssc = calcSscEmployee(gross)
  const tax = calcMonthlyIncomeTax(gross)
  const net = gross - ssc - tax

  const createMutation = useMutation({
    mutationFn: async () => {
      const empCode = `EMP-${String(Date.now()).slice(-5)}`
      const { id: newId } = await employeeService.create({
        employeeCode: empCode,
        firstNameAr: form.firstNameAr,
        lastNameAr: form.lastNameAr,
        firstNameEn: form.firstNameEn,
        lastNameEn: form.lastNameEn,
        nationalId: form.nationalId || null,
        sscNumber: form.sscNumber || null,
        birthDate: form.birthDate || null,
        gender: form.gender || null,
        maritalStatus: form.maritalStatus || null,
        isSpouseWorking: form.maritalStatus === 'Married' ? form.isSpouseWorking : false,
        phone: form.phone || null,
        email: form.email || null,
        addressLine: form.addressLine || null,
        city: form.city || null,
        emergencyContactName: form.emergencyContactName || null,
        emergencyContactPhone: form.emergencyContactPhone || null,
        bankName: form.bankName || null,
        bankIban: form.bankIban || null,
        nationalIdExpiry: form.nationalIdExpiry || null,
        passportNumber: form.passportNumber || null,
        passportExpiry: form.passportExpiry || null,
        departmentId: form.departmentId || null,
        jobTitleId: form.jobTitleId || null,
        branchId: form.branchId || null,
        managerId: form.managerId || null,
        hireDate: form.hireDate,
        isSscExempt: form.isSscExempt,
      })
      await employeeService.addContract(newId, {
        type: form.contractType,
        startDate: form.hireDate,
        endDate: form.contractEndDate || null,
        probationEnd: null,
      })
      if (basic > 0) {
        const allowances: object[] = []
        if (housing > 0) allowances.push({ type: 'Housing', nameAr: 'بدل سكن', nameEn: 'Housing Allowance', amount: housing, isSscSubject: true, isTaxSubject: true })
        if (transport > 0) allowances.push({ type: 'Transport', nameAr: 'بدل مواصلات', nameEn: 'Transport Allowance', amount: transport, isSscSubject: false, isTaxSubject: false })
        await employeeService.addSalary(newId, {
          basicSalary: basic,
          sscDeclaredSalary: basic,
          effectiveFrom: form.hireDate,
          allowances,
        })
      }
      return newId
    },
    onSuccess: (newId) => {
      qc.invalidateQueries({ queryKey: ['employees'] })
      navigate(`/employees/${newId}`)
    },
    onError: (err: any) => setSaveError(err?.response?.data?.error ?? t('common.error')),
  })

  const updateMutation = useMutation({
    mutationFn: () => employeeService.update(id!, {
      firstNameAr: form.firstNameAr,
      lastNameAr: form.lastNameAr,
      firstNameEn: form.firstNameEn,
      lastNameEn: form.lastNameEn,
      maritalStatus: form.maritalStatus || null,
      isSpouseWorking: form.maritalStatus === 'Married' ? form.isSpouseWorking : false,
      phone: form.phone || null,
      email: form.email || null,
      addressLine: form.addressLine || null,
      city: form.city || null,
      emergencyContactName: form.emergencyContactName || null,
      emergencyContactPhone: form.emergencyContactPhone || null,
      bankName: form.bankName || null,
      bankIban: form.bankIban || null,
      nationalIdExpiry: form.nationalIdExpiry || null,
      passportNumber: form.passportNumber || null,
      passportExpiry: form.passportExpiry || null,
      departmentId: form.departmentId || null,
      jobTitleId: form.jobTitleId || null,
      branchId: form.branchId || null,
      managerId: form.managerId || null,
      status: employee?.status ?? 'Active',
      isSscExempt: form.isSscExempt,
    }),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: ['employee', id] })
      qc.invalidateQueries({ queryKey: ['employees'] })
      navigate(`/employees/${id}`)
    },
    onError: (err: any) => setSaveError(err?.response?.data?.error ?? t('common.error')),
  })

  const isSaving = createMutation.isPending || updateMutation.isPending

  const handleSave = () => {
    setSaveError(null)
    if (isEdit) updateMutation.mutate()
    else createMutation.mutate()
  }

  const deptName = (d: { nameAr: string; nameEn: string }) => language === 'ar' ? d.nameAr : d.nameEn

  if (isEdit && empLoading) {
    return <div className="flex justify-center py-24"><LoadingSpinner /></div>
  }

  return (
    <FormContext.Provider value={{ form, setField }}>
    <div className="space-y-6">
      <PageHeader
        title={isEdit ? t('employees.form.editTitle') : t('employees.form.addTitle')}
        actions={
          <button onClick={() => navigate(isEdit ? `/employees/${id}` : '/employees')} className="btn-ghost">
            <span className="material-symbols-outlined text-xl">close</span>
          </button>
        }
      />

      <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 overflow-hidden">
        {/* Tab navigation */}
        <div className="flex border-b border-outline-variant/30">
          {TABS.map((t_) => (
            <button
              key={t_}
              onClick={() => setTab(t_)}
              className={`px-5 py-3.5 text-label-md whitespace-nowrap border-b-2 transition-colors ${
                tab === t_
                  ? 'border-primary-container text-primary-container'
                  : 'border-transparent text-on-surface-variant hover:text-on-surface'
              }`}
            >
              {t(`employees.tabs.${t_}`)}
            </button>
          ))}
        </div>

        <div className="p-6">
          {/* Personal Info */}
          {tab === 'personal' && (
            <div className="grid sm:grid-cols-2 gap-5">
              <Field label={t('employees.form.firstNameEn')} name="firstNameEn" required />
              <Field label={t('employees.form.lastNameEn')} name="lastNameEn" required />
              <Field label={t('employees.form.firstNameAr')} name="firstNameAr" required />
              <Field label={t('employees.form.lastNameAr')} name="lastNameAr" required />
              <Field label={t('employees.form.nationalId')} name="nationalId">
                <input
                  type="text" dir="ltr" maxLength={10} pattern="[0-9]{10}"
                  value={form.nationalId}
                  onChange={(e) => setField('nationalId', e.target.value.replace(/\D/g, ''))}
                  className="input-field"
                  placeholder="1234567890"
                  readOnly={isEdit}
                />
              </Field>
              <Field label={t('employees.form.sscNumber')} name="sscNumber">
                <input type="text" dir="ltr" value={form.sscNumber}
                  onChange={(e) => setField('sscNumber', e.target.value)} className="input-field" />
              </Field>
              <Field label={t('employees.form.email')} name="email" type="email" />
              <Field label={t('employees.form.phone')} name="phone" type="tel" />
              <Field label={t('employees.form.birthDate')} name="birthDate" type="date" />
              <Field label={t('employees.form.gender')} name="gender">
                <select value={form.gender} onChange={(e) => setField('gender', e.target.value)} className="input-field">
                  <option value="">{t('common.selectPlaceholder')}</option>
                  <option value="Male">{t('common.gender.male')}</option>
                  <option value="Female">{t('common.gender.female')}</option>
                </select>
              </Field>
              <Field label={t('employees.form.maritalStatus')} name="maritalStatus">
                <select value={form.maritalStatus} onChange={(e) => setField('maritalStatus', e.target.value)} className="input-field">
                  <option value="">{t('common.selectPlaceholder')}</option>
                  <option value="Single">{t('common.maritalStatus.single')}</option>
                  <option value="Married">{t('common.maritalStatus.married')}</option>
                </select>
              </Field>
              {form.maritalStatus === 'Married' && (
                <Field label={t('employees.form.spouseStatus')} name="isSpouseWorking">
                  <select
                    value={form.isSpouseWorking ? 'working' : 'notWorking'}
                    onChange={(e) => setField('isSpouseWorking', e.target.value === 'working')}
                    className="input-field"
                  >
                    <option value="notWorking">{t('employees.form.spouseNotWorking')}</option>
                    <option value="working">{t('employees.form.spouseWorking')}</option>
                  </select>
                </Field>
              )}
              <Field label={t('employees.form.addressLine')} name="addressLine">
                <input value={form.addressLine} onChange={(e) => setField('addressLine', e.target.value)} className="input-field" />
              </Field>
              <Field label={t('employees.form.city')} name="city">
                <input value={form.city} onChange={(e) => setField('city', e.target.value)} className="input-field" />
              </Field>
              <Field label={t('employees.form.emergencyContactName')} name="emergencyContactName">
                <input value={form.emergencyContactName} onChange={(e) => setField('emergencyContactName', e.target.value)} className="input-field" />
              </Field>
              <Field label={t('employees.form.emergencyContactPhone')} name="emergencyContactPhone">
                <input value={form.emergencyContactPhone} onChange={(e) => setField('emergencyContactPhone', e.target.value)} className="input-field" />
              </Field>
              <Field label={t('employees.form.bankName')} name="bankName">
                <input value={form.bankName} onChange={(e) => setField('bankName', e.target.value)} className="input-field" />
              </Field>
              <Field label={t('employees.form.bankIban')} name="bankIban">
                <input value={form.bankIban} onChange={(e) => setField('bankIban', e.target.value)} className="input-field numeric" dir="ltr" />
              </Field>
              <Field label={t('employees.form.nationalIdExpiry')} name="nationalIdExpiry">
                <input type="date" value={form.nationalIdExpiry} onChange={(e) => setField('nationalIdExpiry', e.target.value)} className="input-field" />
              </Field>
              <Field label={t('employees.form.passportNumber')} name="passportNumber">
                <input value={form.passportNumber} onChange={(e) => setField('passportNumber', e.target.value)} className="input-field numeric" dir="ltr" />
              </Field>
              <Field label={t('employees.form.passportExpiry')} name="passportExpiry">
                <input type="date" value={form.passportExpiry} onChange={(e) => setField('passportExpiry', e.target.value)} className="input-field" />
              </Field>
              <Field label={t('employees.form.department')} name="departmentId" required>
                <select
                  value={form.departmentId}
                  onChange={(e) => { setField('departmentId', e.target.value); setField('jobTitleId', ''); setField('managerId', '') }}
                  className="input-field"
                >
                  <option value="">{t('common.selectPlaceholder')}</option>
                  {departments.map((d) => <option key={d.id} value={d.id}>{deptName(d)}</option>)}
                </select>
              </Field>
              <Field label={t('employees.form.jobTitle')} name="jobTitleId">
                <select value={form.jobTitleId} onChange={(e) => setField('jobTitleId', e.target.value)} className="input-field" disabled={!form.departmentId}>
                  <option value="">{t('common.selectPlaceholder')}</option>
                  {jobTitles.map((j) => <option key={j.id} value={j.id}>{language === 'ar' ? j.nameAr : j.nameEn}</option>)}
                </select>
              </Field>
              <Field label={t('employees.form.branch')} name="branchId" required>
                <select value={form.branchId} onChange={(e) => setField('branchId', e.target.value)} className="input-field">
                  <option value="">{t('common.selectPlaceholder')}</option>
                  {branches.map((b) => <option key={b.id} value={b.id}>{deptName(b)}</option>)}
                </select>
              </Field>
              <Field label={t('employees.form.manager')} name="managerId">
                <select value={form.managerId} onChange={(e) => setField('managerId', e.target.value)} className="input-field">
                  <option value="">{t('employees.form.managerOptional')}</option>
                  {managerCandidates.map((m) => <option key={m.id} value={m.id}>{m.displayName}</option>)}
                </select>
              </Field>
              <Field label={t('employees.form.hireDate')} name="hireDate" type="date" required>
                <input type="date" value={form.hireDate} onChange={(e) => setField('hireDate', e.target.value)}
                  className="input-field" required readOnly={isEdit} />
              </Field>
              <div className="sm:col-span-2 flex items-center gap-3">
                <input
                  type="checkbox"
                  id="isSscExempt"
                  checked={form.isSscExempt}
                  onChange={(e) => setField('isSscExempt', e.target.checked)}
                  className="w-4 h-4 accent-primary-container"
                />
                <label htmlFor="isSscExempt" className="text-label-md text-on-surface cursor-pointer">
                  {t('employees.columns.sscExempt')}
                </label>
              </div>
            </div>
          )}

          {/* Contract */}
          {tab === 'contract' && (
            <div className="grid sm:grid-cols-2 gap-5">
              <Field label={t('employees.form.contractType')} name="contractType">
                <select value={form.contractType} onChange={(e) => setField('contractType', e.target.value)} className="input-field">
                  <option value="Unlimited">{t('employees.form.contractUnlimited')}</option>
                  <option value="Limited">{t('employees.form.contractLimited')}</option>
                </select>
              </Field>
              {form.contractType === 'Limited' && (
                <Field label={t('employees.form.contractEndDate')} name="contractEndDate" type="date" />
              )}
              <div className="sm:col-span-2 p-4 rounded-xl bg-primary-container/5 border border-primary-container/20">
                <p className="text-label-md text-primary-container mb-1">{t('employees.form.jordanLabourLaw')}</p>
                <p className="text-body-sm text-on-surface-variant">{t('employees.form.contractExplanation')}</p>
              </div>
            </div>
          )}

          {/* Salary */}
          {tab === 'salary' && (
            <div className="grid sm:grid-cols-2 gap-5">
              <Field label={t('employees.form.basicSalary')} name="basicSalary" type="number">
                <input type="number" step="0.001" min="0" value={form.basicSalary}
                  onChange={(e) => setField('basicSalary', e.target.value)}
                  className="input-field numeric" placeholder="0.000" />
              </Field>
              <Field label={t('employees.form.housingAllowance')} name="housingAllowance">
                <input type="number" step="0.001" value={form.housingAllowance}
                  onChange={(e) => setField('housingAllowance', e.target.value)} className="input-field numeric" placeholder="0.000" />
              </Field>
              <Field label={t('employees.form.transportAllowance')} name="transportAllowance">
                <input type="number" step="0.001" value={form.transportAllowance}
                  onChange={(e) => setField('transportAllowance', e.target.value)} className="input-field numeric" placeholder="0.000" />
              </Field>
              {gross > 0 && (
                <div className="sm:col-span-2 p-4 rounded-xl bg-surface-container-low border border-outline-variant/30 space-y-2">
                  <p className="text-label-md text-on-surface mb-2">{t('employees.form.salaryPreview')}</p>
                  {[
                    { label: t('employees.form.grossSalary'), value: gross, highlight: false },
                    { label: t('employees.form.ssc'), value: -ssc, highlight: false },
                    { label: t('employees.form.incomeTax'), value: -tax, highlight: false },
                    { label: t('employees.form.netSalary'), value: net, highlight: true },
                  ].map((row) => (
                    <div key={row.label} className={`flex justify-between text-body-sm ${row.highlight ? 'font-bold text-on-surface' : 'text-on-surface-variant'}`}>
                      <span>{row.label}</span>
                      <span className="numeric">{Math.abs(row.value).toFixed(3)} JOD</span>
                    </div>
                  ))}
                  <p className="text-xs text-on-surface-variant pt-1">{t('employees.form.estimateDisclaimer')}</p>
                </div>
              )}
            </div>
          )}
        </div>

        {/* Footer */}
        <div className="px-6 py-4 border-t border-outline-variant/20 bg-surface-container-low/50">
          {saveError && (
            <p className="text-error text-body-sm mb-3">{saveError}</p>
          )}
          <div className="flex justify-between items-center">
            <button onClick={() => navigate(isEdit ? `/employees/${id}` : '/employees')} className="btn-secondary">
              {t('common.cancel')}
            </button>
            <div className="flex gap-2">
              {tab !== 'personal' && (
                <button onClick={() => setTab(TABS[TABS.indexOf(tab) - 1])} className="btn-secondary">
                  ← {t('common.back')}
                </button>
              )}
              {!isEdit && tab !== 'salary' ? (
                <button onClick={() => setTab(TABS[TABS.indexOf(tab) + 1])} className="btn-primary">
                  {t('common.next')} →
                </button>
              ) : (
                <button className="btn-primary" onClick={handleSave} disabled={isSaving}>
                  {isSaving ? (
                    <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
                  ) : (
                    <span className="material-symbols-outlined text-base">save</span>
                  )}
                  {t('employees.form.save')}
                </button>
              )}
            </div>
          </div>
        </div>
      </div>
    </div>
    </FormContext.Provider>
  )
}
