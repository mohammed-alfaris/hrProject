import { api } from '../lib/api'

export interface TaxBracket {
  id: string; effectiveYear: number; lowerBound: number; upperBound?: number; rate: number; sortOrder: number
}

export interface TaxExemption {
  id: string; effectiveYear: number; individualAmount: number; familyAmount?: number
}

export interface TaxSimulateResult {
  grossMonthly: number; annualGross: number; taxableAnnual: number
  annualTax: number; monthlyTax: number; effectiveRate: number
}

export const taxService = {
  getBrackets: (year: number) =>
    api.get<TaxBracket[]>(`/tax/brackets/${year}`).then(r => r.data),

  getExemption: (year: number) =>
    api.get<TaxExemption>(`/tax/exemptions/${year}`).then(r => r.data),

  simulate: (grossMonthly: number, exemption: number, brackets: { lowerBound: number; upperBound?: number; rate: number }[]) =>
    api.post<TaxSimulateResult>('/tax/simulate', { grossMonthly, exemption, brackets }).then(r => r.data),

  replaceBrackets: (year: number, brackets: { lowerBound: number; upperBound?: number; rate: number }[]) =>
    api.post(`/tax/brackets/${year}`, brackets),

  updateExemption: (year: number, individualAmount: number, familyAmount?: number) =>
    api.put(`/tax/exemptions/${year}`, { individualAmount, familyAmount }),
}
