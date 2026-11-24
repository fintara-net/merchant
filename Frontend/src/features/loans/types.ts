/**
 * The LOS API's request and response shapes, kept the same so the sample
 * engine can be swapped for the real API. Money is always paisa (Rs. 1 = 100 paisa).
 */

export type Stage =
  | 'OTP_SENT'
  | 'BANK_REVIEW'
  | 'PRE_APPROVED'
  | 'DOWN_PAYMENT_PENDING'
  | 'CASH_PENDING'
  | 'BOOKING'
  | 'BOOKED'
  | 'REJECTED'
  | 'CANCELLED'

export const LOAN_STATUSES = ['DRAFT', 'APPLIED', 'APPROVED', 'REJECTED', 'CANCELLED'] as const
export type LoanStatus = (typeof LOAN_STATUSES)[number]

export type DownPaymentMode = 'QR' | 'CASH_AND_QR' | 'CASH'
export type QrStatus = 'WAITING' | 'SCANNED' | 'PAID' | 'FAILED' | 'EXPIRED' | 'CANCELLED'
export type CloseReason =
  'BANK_REJECTED' | 'CANCELLED_BY_STORE' | 'EDITED_BY_STORE' | 'OTP_ATTEMPTS' | 'BOOKING_FAILED'
export type PaymentOutcome = 'SCANNED' | 'PAID' | 'PAID_OTHER_ACCOUNT' | 'FAILED'

export interface Plan {
  tenure: number
  loanPaisa: number
  downPaymentPaisa: number
  emiPaisa: number
  lastEmiPaisa: number
  /** Off the MRP, when the store or bank gives one (not in the LOS API yet) */
  discountPaisa?: number | null
  /** Charged by the bank or OneBNPL, when there is one (not in the LOS API yet) */
  serviceFeePaisa?: number | null
}

export interface Bank {
  id: string
  code: string
  name: string
  shortName: string
  isMock: boolean
  /** The bank's lending rules (empty / null: no limit) */
  tenures?: number[]
  minLoanPaisa?: number | null
  maxLoanPaisa?: number | null
}

export interface Rules {
  minQrPaisa: number
  verifyPaisa: number
  qrExpirySec: number
  otpLength: number
}

export interface Product {
  id: string
  sku: string
  name: string
  brand: string
  categorySlug: string
  categoryName: string
  mrpPaisa: number
  /** Share financed by the bank, in basis points (8000 = 80%) */
  financeBps: number
  plans: Plan[]
}

export interface Catalog {
  categories: { slug: string; name: string }[]
  brands: string[]
  products: Product[]
  banks: Bank[]
  rules: Rules
}

export interface ScheduleItem {
  seq: number
  /** yyyy-mm-dd */
  dueDate: string
  amountPaisa: number
}

export interface Quote {
  productId: string
  mrpPaisa: number
  financeBps: number
  plan: Plan
  schedule: ScheduleItem[]
}

export interface Application {
  id: string
  reference: string
  stage: Stage
  stageLabel: string
  status: LoanStatus
  closeReason: CloseReason | null
  closeReasonText: string | null
  bankMessage: string | null
  createdAt: string
  updatedAt: string
  serverTime: string
  store: { id: string; code: string; name: string }
  product: { id: string; name: string }
  bank: Bank
  customer: { accountName: string; accountNoMasked: string; mobileMasked: string }
  plan: Plan & { mrpPaisa: number; financeBps: number }
  instalments: ScheduleItem[]
  otp: null | {
    length: number
    sentAt: string | null
    resendAvailableAt: string
    resendsLeft: number
    attemptsLeft: number
    expiresAt: string
    demoCode: string | null
  }
  consent: { text: string; givenAt: string | null }
  offer: null | {
    loanOfferRef: string
    expiresAt: string | null
    decidedAt: string | null
    /**
     * The loan the customer is eligible for (LOS v0.3 "eligible_amount"). Less than the plan's
     * loan means a partial approval; absent means the full loan.
     */
    eligibleLoanPaisa?: number | null
    /** When the store accepted a revised (partial) offer; the plan then carries the lower loan */
    revisedAcceptedAt?: string | null
  }
  downPayment: null | {
    mode: DownPaymentMode
    cashPaisa: number
    qrPaisa: number
    qrPaidAt: string | null
    cashReceiptNo: string | null
    cashConfirmedAt: string | null
  }
  qr: null | {
    qrRef: string
    purpose: 'DOWN_PAYMENT' | 'ACCOUNT_VERIFICATION'
    amountPaisa: number
    status: QrStatus
    expiresAt: string
    scannedAt: string | null
    paidAt: string | null
    failureReason: string | null
    failureText: string | null
  }
  booking: null | { loanAccountNo: string | null; bookedAt: string | null }
  /** The handset, recorded with the down payment (IMEI verified by the store) */
  device: null | { imei: string }
  /** The store settled the booked loan with its VAT bill (demo only: not in the LOS API yet) */
  settlement: null | { settledAt: string; billFileName: string }
  rules: Rules
  /** The bank is a demo bank: the screens offer buttons that act as the customer */
  mockTools: boolean
}

export interface ApplicationListItem {
  id: string
  reference: string
  createdAt: string
  stage: Stage
  stageLabel: string
  status: LoanStatus
  storeName: string
  productName: string
  bank: { code: string; name: string; shortName: string }
  accountName: string
  mobileMasked: string
  tenure: number
  emiPaisa: number
  loanPaisa: number
  mrpPaisa: number
  loanOfferRef: string | null
}

export interface ApplicationList {
  items: ApplicationListItem[]
  total: number
  page: number
  pageSize: number
}

/** Settlement periods, as on Payments > Settlements */
export type SettlementRange = 'today' | 'yesterday' | '7d' | '30d' | 'month'

/** A booked loan is "to settle" until the store uploads its VAT bill, then "settled" */
export const SETTLEMENT_STATES = ['PENDING', 'SETTLED'] as const
export type SettlementState = (typeof SETTLEMENT_STATES)[number]

/** An approved (booked) loan: the bank pays the loan amount to the store */
export interface LoanSettlement extends ApplicationListItem {
  /** When the loan was booked */
  approvedAt: string
  loanAccountNo: string | null
  downPaymentPaisa: number
  settlementState: SettlementState
  settledAt: string | null
  billFileName: string | null
}

export interface LoanSettlementList {
  items: LoanSettlement[]
  total: number
  /** Sum of the loan amounts of every settlement that matches, not just this page */
  totalLoanPaisa: number
  page: number
  pageSize: number
}

export interface LoanStats {
  started: number
  inProgress: number
  booked: number
  rejected: number
  cancelled: number
  bookedLoanPaisa: number
  bookedSalesPaisa: number
}

export interface LoanSummary {
  today: LoanStats
  last30Days: LoanStats
  recent: ApplicationListItem[]
}

export interface NewApplication {
  productId: string
  tenure: number
  bankId: string
  /** The real bank picked from LOS's list (the sample engine uses it until the real API is wired) */
  bank?: { id: string; code: string; name: string }
  accountNumber: string
  accountName: string
  mobile: string
}
