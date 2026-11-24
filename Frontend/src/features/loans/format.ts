import { formatMoney } from '@/features/transactions'

/** Paisa as rupees, e.g. 939980 → "Rs. 9,399.80" (Nepali digit grouping) */
export const rs = (paisa: number) => `Rs. ${formatMoney(paisa)}`

/** A monthly installment: the bank sets the exact amount, so it's shown as approximate */
export const approxRs = (paisa: number) => `approx. ${rs(paisa)}`

/** Basis points as a percentage, e.g. 8000 → "80%" */
export const pct = (bps: number, digits = 0) => `${(bps / 100).toFixed(digits)}%`

/** Seconds as mm:ss */
export function mmss(totalSeconds: number) {
  const s = Math.max(0, Math.floor(totalSeconds))
  return `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`
}

/** Typed rupees ("2500.5") to paisa, or NaN when it isn't a valid amount */
export function rupeesToPaisa(value: string) {
  const text = value.trim()
  if (!/^\d+(\.\d{1,2})?$/.test(text)) return Number.NaN
  const [whole, frac = ''] = text.split('.')
  return Number(whole) * 100 + Number(frac.padEnd(2, '0'))
}
