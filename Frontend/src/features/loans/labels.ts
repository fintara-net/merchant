import type { ComponentProps } from 'react'
import type { Badge } from '@/components/ui/badge'
import { hasPendingRevisedOffer, rs } from './format'
import type {
  Application,
  DownPaymentMode,
  ListedStatus,
  LoanStatus,
  SettlementRange,
  SettlementState,
  Stage,
  StageRef,
} from './types'

export const LOAN_STATUS_LABELS: Record<LoanStatus, string> = {
  DRAFT: 'Draft',
  PRE_APPROVED: 'Pre-Approved',
  APPROVED: 'Approved',
  SETTLED: 'Settled',
  REJECTED: 'Not Eligible',
  CANCELLED: 'Cancelled',
}

export const LOAN_STATUS_TONES: Record<LoanStatus, ComponentProps<typeof Badge>['tone']> = {
  DRAFT: 'neutral',
  PRE_APPROVED: 'warning',
  APPROVED: 'success',
  SETTLED: 'brand',
  REJECTED: 'neutral',
  CANCELLED: 'neutral',
}

/**
 * The statuses Reports filters by. Settled loans are listed too and match Approved (the bank
 * approved them); their rows show Settled. Not eligible and cancelled applications aren't listed.
 */
export const LISTED_LOAN_STATUSES = [
  'DRAFT',
  'PRE_APPROVED',
  'APPROVED',
] as const satisfies readonly ListedStatus[]

/** Stages before the bank's answer (Draft), and from pre-approval until booked (Pre-Approved) */
const DRAFT_STAGES: readonly Stage[] = ['OTP_SENT', 'BANK_REVIEW']
const PRE_APPROVED_STAGES: readonly Stage[] = [
  'PRE_APPROVED',
  'DOWN_PAYMENT_PENDING',
  'CASH_PENDING',
  'BOOKING',
]

/** The status the lists show for an application, as in the demo */
export function statusOf(app: { stage: Stage; settlement?: unknown }): LoanStatus {
  if (app.stage === 'BOOKED') return app.settlement ? 'SETTLED' : 'APPROVED'
  if (DRAFT_STAGES.includes(app.stage)) return 'DRAFT'
  if (PRE_APPROVED_STAGES.includes(app.stage)) return 'PRE_APPROVED'
  return app.stage === 'REJECTED' ? 'REJECTED' : 'CANCELLED'
}

/**
 * The number an application is known by at its stage, as in the demo: the Delivery Order
 * Invoice No. once booked, the Pre-Approval No. from pre-approval, the Loan Eligibility No. while
 * with the bank (or not eligible), and the Application No. before that.
 */
export function stageRef(app: {
  stage: Stage
  reference: string
  eligibilityNo?: string | null
  preApprovalNo?: string | null
  deliveryInvoiceNo?: string | null
}): StageRef {
  if (app.stage === 'BOOKED' && app.deliveryInvoiceNo) {
    return { label: 'DOI No.', value: app.deliveryInvoiceNo }
  }
  if (PRE_APPROVED_STAGES.includes(app.stage) && app.preApprovalNo) {
    return { label: 'Pre-Approval No.', value: app.preApprovalNo }
  }
  if ((app.stage === 'BANK_REVIEW' || app.stage === 'REJECTED') && app.eligibilityNo) {
    return { label: 'Loan Eligibility No.', value: app.eligibilityNo }
  }
  return { label: 'Application No.', value: app.reference }
}

/** The Digital Lending settlement periods, as in the demo */
export const LENDING_SETTLEMENT_RANGES = [
  { value: 'today', label: 'Today' },
  { value: 'yesterday', label: 'Yesterday' },
  { value: '7d', label: 'Last 7 Days' },
  { value: '15d', label: 'Last 15 Days' },
  { value: '30d', label: 'Last 30 Days' },
] as const satisfies readonly { value: SettlementRange; label: string }[]

/** How the customer paid, as the lists and settlements say it */
export const PAYMENT_METHOD_LABELS: Record<'LOAN' | 'VCC', string> = {
  LOAN: 'BNPL EMI',
  VCC: 'Fonepay VCC',
}

export const SETTLEMENT_STATE_LABELS: Record<SettlementState, string> = {
  PENDING: 'To settle',
  SETTLED: 'Settled',
}

export const REVISED_OFFER_LABEL = 'Revised offer, waiting for the store'

/** Where the application is, in words a store understands */
export const STAGE_LABELS: Record<Stage, string> = {
  OTP_SENT: 'Waiting for the customer’s code',
  BANK_REVIEW: 'With the bank',
  PRE_APPROVED: 'Pre-approved, down payment not chosen',
  DOWN_PAYMENT_PENDING: 'Waiting for the QR payment',
  CASH_PENDING: 'Waiting for cash',
  BOOKING: 'Bank is booking the loan',
  BOOKED: 'Loan booked',
  REJECTED: 'Not eligible at this bank',
  CANCELLED: 'Cancelled',
}

/** A paid VCC sale reaches BOOKED without a loan */
export const VCC_PAID_LABEL = 'Booked (Fonepay VCC)'

/** The stage in words, for a loan or a VCC sale */
export function stageLabelOf(stage: Stage, paymentMethod?: 'LOAN' | 'VCC') {
  return paymentMethod === 'VCC' && stage === 'BOOKED' ? VCC_PAID_LABEL : STAGE_LABELS[stage]
}

export const STAGE_HEADINGS: Record<Stage, { title: string }> = {
  OTP_SENT: { title: 'Verify Customer' },
  BANK_REVIEW: { title: 'Bank Approval' },
  PRE_APPROVED: { title: 'Down Payment' },
  DOWN_PAYMENT_PENDING: { title: 'Down Payment' },
  CASH_PENDING: { title: 'Down Payment' },
  BOOKING: { title: 'Bank Approval' },
  BOOKED: { title: 'Delivery Order' },
  REJECTED: { title: 'Not Eligible Right Now' },
  CANCELLED: { title: 'Application Closed' },
}

/**
 * The application page's title band. Once the bank approves, it congratulates the customer and
 * says what happens next, instead of a "Down Payment" title.
 */
export function applicationHeading(app: Application): {
  title: string
  description?: string
  /** Green for the approval, as the old congratulations box was */
  tone?: 'success'
} {
  if (app.paymentMethod === 'VCC' && app.stage === 'DOWN_PAYMENT_PENDING') {
    return { title: 'Down Payment by Fonepay VCC' }
  }
  if (hasPendingRevisedOffer(app)) return { title: 'Revised Offer' }
  if (app.stage !== 'PRE_APPROVED') return STAGE_HEADINGS[app.stage]
  const eligible = app.offer?.eligibleLoanPaisa
  const decision =
    eligible != null && eligible < app.plan.loanPaisa
      ? `${app.bank.name} approved a loan of ${rs(eligible)} against the requested ${rs(app.plan.loanPaisa)}.`
      : `${app.bank.name} has approved your BNPL EMI.`
  return {
    title: `Congratulations, ${app.customer.accountName}!`,
    tone: 'success',
    description: `${decision} Choose how the down payment of ${rs(app.plan.downPaymentPaisa)} is paid.`,
  }
}

/** How the down payment was paid, as the receipt says it */
export const DOWN_PAYMENT_MODE_LABELS: Record<DownPaymentMode, string> = {
  QR: 'Mobile Banking (QR)',
  CASH_AND_QR: 'Cash + Mobile Banking',
  CASH: 'Cash',
}

/** What the store agrees to when it sells without the IMEI; kept word for word on the loan */
export const imeiWaiverText = (merchantName: string) =>
  `I agree to sell this product without its IMEI number. Because the phone can't be identified ` +
  `or locked, ${merchantName} will pay Fintara's commission for this loan directly.`
