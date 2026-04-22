import React, { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { PageHeader } from '../../../components/ui/PageHeader'
import { Modal } from '../../../components/ui/Modal'
import { LoadingSpinner } from '../../../components/ui/LoadingSpinner'
import { taxService } from '../../../services/tax'

const NOW = new Date()

export function TaxSettingsPage() {
  const { t } = useTranslation()
  const qc = useQueryClient()
  const [year, setYear] = useState(NOW.getFullYear())
  const [simSalary, setSimSalary] = useState('')
  const [editOpen, setEditOpen] = useState(false)
  const [editBrackets, setEditBrackets] = useState<
    { lowerBound: string; upperBound: string; rate: string }[]
  >([])

  const { data: brackets, isLoading: bracketsLoading } = useQuery({
    queryKey: ['tax-brackets', year],
    queryFn: () => taxService.getBrackets(year),
  })

  const { data: exemption } = useQuery({
    queryKey: ['tax-exemption', year],
    queryFn: () => taxService.getExemption(year),
  })

  const annual = parseFloat(simSalary) || 0
  const individualExemption = exemption?.individualAmount ?? 9000

  const { data: simResult, isLoading: simLoading } = useQuery({
    queryKey: ['tax-simulate', annual, brackets],
    queryFn: () => taxService.simulate(
      annual / 12,
      individualExemption,
      (brackets ?? []).map((b) => ({ lowerBound: b.lowerBound, upperBound: b.upperBound, rate: b.rate })),
    ),
    enabled: annual > 0 && (brackets?.length ?? 0) > 0,
  })

  const replaceMutation = useMutation({
    mutationFn: () => taxService.replaceBrackets(
      year,
      editBrackets.map((b) => ({
        lowerBound: parseFloat(b.lowerBound) || 0,
        upperBound: b.upperBound ? parseFloat(b.upperBound) : undefined,
        rate: parseFloat(b.rate) / 100,
      })),
    ),
    onSuccess: () => { qc.invalidateQueries({ queryKey: ['tax-brackets', year] }); setEditOpen(false) },
  })

  const openEdit = () => {
    setEditBrackets(
      (brackets ?? []).map((b) => ({
        lowerBound: String(b.lowerBound),
        upperBound: b.upperBound && b.upperBound < 1_000_000 ? String(b.upperBound) : '',
        rate: String((b.rate * 100).toFixed(0)),
      })),
    )
    setEditOpen(true)
  }

  return (
    <div className="space-y-6">
      <PageHeader
        title={t('tax.title')}
        subtitle={t('tax.subtitle')}
        actions={
          <div className="flex gap-2">
            <select value={year} onChange={(e) => setYear(+e.target.value)} className="input-field w-auto">
              {[2024, 2025, 2026].map((y) => <option key={y}>{y}</option>)}
            </select>
            <button className="btn-primary" onClick={openEdit}>
              <span className="material-symbols-outlined text-base">edit</span>
              {t('tax.editBrackets')}
            </button>
          </div>
        }
      />

      <div className="grid lg:grid-cols-3 gap-6">
        {/* Left: Exemptions + brackets */}
        <div className="lg:col-span-2 space-y-4">
          <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-6">
            <h2 className="text-h3 text-on-surface mb-4">{t('tax.brackets')} — {year}</h2>

            {/* Exemptions */}
            <div className="grid sm:grid-cols-2 gap-4 mb-6 pb-6 border-b border-outline-variant/20">
              <div className="p-4 rounded-xl bg-primary-container/5 border border-primary-container/20">
                <p className="text-label-sm text-on-surface-variant uppercase tracking-wider mb-1">
                  {t('tax.individualExemption')}
                </p>
                <p className="text-h2 font-bold text-primary-container numeric">
                  {(exemption?.individualAmount ?? 9000).toLocaleString()} JOD
                </p>
              </div>
              {exemption?.familyAmount && (
                <div className="p-4 rounded-xl bg-success-container/50 border border-success/20">
                  <p className="text-label-sm text-on-surface-variant uppercase tracking-wider mb-1">
                    {t('tax.familyExemption')}
                  </p>
                  <p className="text-h2 font-bold text-success numeric">
                    {exemption.familyAmount.toLocaleString()} JOD
                  </p>
                </div>
              )}
            </div>

            {bracketsLoading ? (
              <div className="py-8 flex justify-center"><LoadingSpinner /></div>
            ) : (
              <table className="w-full text-body-sm">
                <thead>
                  <tr className="bg-surface-container-low">
                    {['#', t('tax.lowerBound'), t('tax.upperBound'), t('tax.rate')].map((h) => (
                      <th key={h} className="text-start px-3 py-2.5 text-label-sm text-on-surface-variant uppercase tracking-wider">{h}</th>
                    ))}
                  </tr>
                </thead>
                <tbody className="divide-y divide-outline-variant/20">
                  {(brackets ?? []).map((b, i) => (
                    <tr key={b.id} className="hover:bg-surface-container/40">
                      <td className="px-3 py-3 text-on-surface-variant">{i + 1}</td>
                      <td className="px-3 py-3 numeric text-on-surface">{b.lowerBound.toLocaleString()}</td>
                      <td className="px-3 py-3 numeric text-on-surface">
                        {b.upperBound && b.upperBound < 1_000_000 ? b.upperBound.toLocaleString() : '∞'}
                      </td>
                      <td className="px-3 py-3">
                        <span className="badge badge-primary">{(b.rate * 100).toFixed(0)}%</span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        </div>

        {/* Right: Tax simulator */}
        <div className="bg-white rounded-xl shadow-level-1 border border-outline-variant/30 p-6 h-fit">
          <h2 className="text-h3 text-on-surface mb-4">{t('tax.simulate')}</h2>
          <div className="space-y-4">
            <div className="space-y-1">
              <label className="text-label-md text-on-surface">{t('tax.annualSalary')}</label>
              <input
                type="number"
                step="100"
                value={simSalary}
                onChange={(e) => setSimSalary(e.target.value)}
                className="input-field numeric"
                placeholder="e.g. 24000"
              />
            </div>

            {annual > 0 && (
              <div className="space-y-3 pt-4 border-t border-outline-variant/20">
                {simLoading ? (
                  <div className="flex justify-center py-4"><LoadingSpinner /></div>
                ) : simResult ? (
                  <>
                    {[
                      { label: t('tax.annualGross'), value: simResult.annualGross, isDeduction: false },
                      { label: t('tax.individualExemption'), value: -individualExemption, isDeduction: true },
                      { label: t('tax.taxableIncome'), value: simResult.taxableAnnual, isDeduction: false },
                      { label: t('tax.simulatedTax'), value: simResult.annualTax, isDeduction: false, bold: true },
                      { label: t('tax.monthlyWithholding'), value: simResult.monthlyTax, isDeduction: false, bold: true },
                      { label: t('tax.effectiveRate'), value: null, rate: simResult.effectiveRate },
                    ].map((row) => (
                      <div key={row.label} className={`flex justify-between text-body-sm ${row.bold ? 'font-bold' : ''}`}>
                        <span className={row.bold ? 'text-on-surface' : 'text-on-surface-variant'}>{row.label}</span>
                        {row.rate !== undefined ? (
                          <span className="numeric text-secondary">{(row.rate * 100).toFixed(2)}%</span>
                        ) : (
                          <span className={`numeric ${row.isDeduction ? 'text-error' : row.bold ? 'text-primary-container' : 'text-on-surface'}`}>
                            {row.isDeduction ? '(' : ''}{Math.abs(row.value!).toFixed(3)} JOD{row.isDeduction ? ')' : ''}
                          </span>
                        )}
                      </div>
                    ))}
                    <p className="text-xs text-on-surface-variant pt-1">
                      {t('tax.estimateDisclaimer')}
                    </p>
                  </>
                ) : null}
              </div>
            )}
          </div>
        </div>
      </div>

      {/* Edit brackets modal */}
      <Modal
        open={editOpen}
        onClose={() => setEditOpen(false)}
        title={t('tax.modal.title', { year })}
        size="lg"
        footer={
          <>
            <button className="btn-secondary" onClick={() => setEditOpen(false)}>{t('common.cancel')}</button>
            <button
              className="btn-primary"
              onClick={() => replaceMutation.mutate()}
              disabled={replaceMutation.isPending}
            >
              {replaceMutation.isPending ? (
                <div className="w-4 h-4 border-2 border-white/30 border-t-white rounded-full animate-spin" />
              ) : <span className="material-symbols-outlined text-base">save</span>}
              {t('tax.modal.saveBrackets')}
            </button>
          </>
        }
      >
        <p className="text-body-sm text-on-surface-variant mb-4">
          {t('tax.modal.note')}
        </p>
        <div className="space-y-2">
          {editBrackets.map((b, i) => (
            <div key={i} className="grid grid-cols-3 gap-3 items-center p-3 rounded-lg border border-outline-variant/30">
              <div>
                <label className="text-xs text-on-surface-variant">{t('tax.modal.fromLabel')}</label>
                <input
                  value={b.lowerBound}
                  onChange={(e) => setEditBrackets((prev) => prev.map((x, j) => j === i ? { ...x, lowerBound: e.target.value } : x))}
                  type="number" className="input-field mt-0.5 numeric"
                />
              </div>
              <div>
                <label className="text-xs text-on-surface-variant">{t('tax.modal.toLabel')}</label>
                <input
                  value={b.upperBound}
                  onChange={(e) => setEditBrackets((prev) => prev.map((x, j) => j === i ? { ...x, upperBound: e.target.value } : x))}
                  placeholder="∞" type="number" className="input-field mt-0.5 numeric"
                />
              </div>
              <div>
                <label className="text-xs text-on-surface-variant">{t('tax.modal.rateLabel')}</label>
                <input
                  value={b.rate}
                  onChange={(e) => setEditBrackets((prev) => prev.map((x, j) => j === i ? { ...x, rate: e.target.value } : x))}
                  type="number" className="input-field mt-0.5 numeric"
                />
              </div>
            </div>
          ))}
        </div>
        {replaceMutation.isError && (
          <p className="text-error text-body-sm mt-3">
            {(replaceMutation.error as any)?.response?.data?.message ?? t('tax.saveError')}
          </p>
        )}
      </Modal>
    </div>
  )
}
