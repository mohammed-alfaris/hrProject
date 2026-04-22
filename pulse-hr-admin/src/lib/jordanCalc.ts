// Display-only helpers — authoritative calculations happen in the backend

const SSC_EMPLOYEE_RATE = 0.075
const SSC_EMPLOYER_RATE = 0.1425
const SSC_MONTHLY_CAP = 3500
const INDIVIDUAL_EXEMPTION_ANNUAL = 9000

const TAX_BRACKETS = [
  { lower: 0, upper: 5000, rate: 0.05 },
  { lower: 5000, upper: 10000, rate: 0.10 },
  { lower: 10000, upper: 15000, rate: 0.15 },
  { lower: 15000, upper: 20000, rate: 0.20 },
  { lower: 20000, upper: 1_000_000, rate: 0.25 },
]

export function calcSscEmployee(grossMonthly: number): number {
  const base = Math.min(grossMonthly, SSC_MONTHLY_CAP)
  return parseFloat((base * SSC_EMPLOYEE_RATE).toFixed(3))
}

export function calcSscEmployer(grossMonthly: number): number {
  const base = Math.min(grossMonthly, SSC_MONTHLY_CAP)
  return parseFloat((base * SSC_EMPLOYER_RATE).toFixed(3))
}

export function isSscCapped(grossMonthly: number): boolean {
  return grossMonthly >= SSC_MONTHLY_CAP
}

export function calcMonthlyIncomeTax(grossMonthly: number): number {
  const annual = grossMonthly * 12
  const taxable = Math.max(0, annual - INDIVIDUAL_EXEMPTION_ANNUAL)
  let tax = 0
  for (const bracket of TAX_BRACKETS) {
    if (taxable <= bracket.lower) break
    const amount = Math.min(taxable, bracket.upper) - bracket.lower
    tax += amount * bracket.rate
  }
  return parseFloat((tax / 12).toFixed(3))
}

export function formatJod(amount: number, locale = 'en-JO'): string {
  return new Intl.NumberFormat(locale, {
    style: 'currency',
    currency: 'JOD',
    minimumFractionDigits: 3,
  }).format(amount)
}

export function formatJodCompact(amount: number): string {
  if (amount >= 1_000_000) return `${(amount / 1_000_000).toFixed(1)}M JOD`
  if (amount >= 1_000) return `${(amount / 1_000).toFixed(1)}K JOD`
  return `${amount.toFixed(3)} JOD`
}
