import type { ComponentProps } from 'react'
import type { Badge } from '@/components/ui/badge'
import type { DownPaymentMode, LoanStatus, Stage } from './types'

export const LOAN_STATUS_LABELS: Record<LoanStatus, string> = {
  DRAFT: 'Draft',
  APPLIED: 'Applied',
  APPROVED: 'Approved',
  REJECTED: 'Not eligible',
  CANCELLED: 'Cancelled',
}

export const LOAN_STATUS_TONES: Record<LoanStatus, ComponentProps<typeof Badge>['tone']> = {
  DRAFT: 'neutral',
  APPLIED: 'warning',
  APPROVED: 'success',
  REJECTED: 'neutral',
  CANCELLED: 'neutral',
}

/** Where the application is, in words a store understands */
export const STAGE_LABELS: Record<Stage, string> = {
  OTP_SENT: 'Waiting for the customer’s code',
  BANK_REVIEW: 'With the bank',
  PRE_APPROVED: 'Approved, down payment not chosen',
  DOWN_PAYMENT_PENDING: 'Waiting for the QR payment',
  CASH_PENDING: 'Waiting for cash',
  BOOKING: 'Bank is booking the loan',
  BOOKED: 'Loan booked',
  REJECTED: 'Not eligible at this bank',
  CANCELLED: 'Cancelled',
}

/** The public status a stage counts as: approved means the loan is booked */
export const STAGE_STATUS: Record<Stage, LoanStatus> = {
  OTP_SENT: 'DRAFT',
  BANK_REVIEW: 'APPLIED',
  PRE_APPROVED: 'APPLIED',
  DOWN_PAYMENT_PENDING: 'APPLIED',
  CASH_PENDING: 'APPLIED',
  BOOKING: 'APPLIED',
  BOOKED: 'APPROVED',
  REJECTED: 'REJECTED',
  CANCELLED: 'CANCELLED',
}

/** The page heading for each stage */
export const STAGE_HEADINGS: Record<Stage, { title: string }> = {
  OTP_SENT: { title: 'Verify customer' },
  BANK_REVIEW: { title: 'Bank approval' },
  PRE_APPROVED: { title: 'Down payment' },
  DOWN_PAYMENT_PENDING: { title: 'Down payment' },
  CASH_PENDING: { title: 'Down payment' },
  BOOKING: { title: 'Bank approval' },
  BOOKED: { title: 'Purchase complete' },
  REJECTED: { title: 'Not eligible right now' },
  CANCELLED: { title: 'Application closed' },
}

/** How the down payment was paid, as the receipt says it */
export const DOWN_PAYMENT_MODE_LABELS: Record<DownPaymentMode, string> = {
  QR: 'Mobile banking (QR)',
  CASH_AND_QR: 'Cash + mobile banking',
  CASH: 'Cash (Rs 1 by mobile banking to verify)',
}
