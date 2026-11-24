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

/**
 * A plan with a different loan, as after a partial approval: same price and months, so the down
 * payment takes up the difference. Installments are whole rupees; the last one evens out.
 */
export function planWithLoan(mrpPaisa: number, loanPaisa: number, tenure: number) {
  const emiPaisa = Math.floor(loanPaisa / tenure / 100) * 100
  return {
    tenure,
    loanPaisa,
    downPaymentPaisa: mrpPaisa - loanPaisa,
    emiPaisa,
    lastEmiPaisa: loanPaisa - emiPaisa * (tenure - 1),
  }
}

/** A partial approval the store hasn't accepted yet: the "Revised offer" screen shows */
export function hasPendingRevisedOffer(app: {
  plan: { loanPaisa: number }
  offer: { eligibleLoanPaisa?: number | null; revisedAcceptedAt?: string | null } | null
  stage: string
}) {
  const eligible = app.offer?.eligibleLoanPaisa
  return (
    app.stage === 'PRE_APPROVED' &&
    eligible != null &&
    eligible < app.plan.loanPaisa &&
    !app.offer?.revisedAcceptedAt
  )
}
