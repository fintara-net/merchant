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

/**
 * Where an application is, as the lists show it (as in the demo): Draft until the bank answers,
 * Pre-Approved until the loan is booked, Approved once booked, Settled once the store has
 * settled it. Not eligible and cancelled applications are kept but not listed.
 */
export const LOAN_STATUSES = [
  'DRAFT',
  'PRE_APPROVED',
  'APPROVED',
  'SETTLED',
  'REJECTED',
  'CANCELLED',
] as const
export type LoanStatus = (typeof LOAN_STATUSES)[number]

/** The number an application is known by at its stage, e.g. "Pre-Approval No." PA-… */
export interface StageRef {
  label: string
  value: string
}

export type DownPaymentMode = 'QR' | 'CASH_AND_QR' | 'CASH'
export type QrStatus = 'WAITING' | 'SCANNED' | 'PAID' | 'FAILED' | 'EXPIRED' | 'CANCELLED'
export type CloseReason =
  'BANK_REJECTED' | 'CANCELLED_BY_STORE' | 'EDITED_BY_STORE' | 'OTP_ATTEMPTS' | 'BOOKING_FAILED'

/** What identifies the item sold: phones have an IMEI, everything else a serial number */
export type DeviceLabel = 'IMEI Number' | 'Serial Number'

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
  /** The maker's model number, e.g. "SM-A566E" (sample data; not in the LOS API yet) */
  model?: string
  /** Key specifications, shown on the new application page (sample data) */
  specs?: string[]
  /** A photo of the product, from Products */
  imageUrl?: string
  /** What the store records at the down payment for this product */
  deviceLabel?: DeviceLabel
  /** The phone can be locked if the customer misses EMIs (needs its IMEI) */
  deviceLockEnabled?: boolean
}

export interface Catalog {
  categories: { slug: string; name: string }[]
  brands: string[]
  products: Product[]
  banks: Bank[]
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

/** How the customer pays: an EMI loan through the bank, or by VCC (bank and plan, no account or credit check) */
export type PaymentMethod = 'LOAN' | 'VCC'

export interface Application {
  id: string
  reference: string
  /** Absent on older answers: a loan */
  paymentMethod?: PaymentMethod
  stage: Stage
  stageLabel: string
  status: LoanStatus
  closeReason: CloseReason | null
  closeReasonText: string | null
  bankMessage: string | null
  createdAt: string
  updatedAt: string
  serverTime: string
  /** Loan Eligibility No. (LA-…), given once the customer verifies the OTP; a draft has none */
  eligibilityNo?: string | null
  store: { id: string; code: string; name: string }
  /** The outlet it was sold at, and its branch; none for merchants without outlets */
  outlet?: LoanOutlet | null
  product: { id: string; name: string; deviceLabel?: DeviceLabel; deviceLockEnabled?: boolean }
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
    /** The number the bank texted, masked by the bank */
    sentTo: string
  }
  consent: { text: string; givenAt: string | null }
  offer: null | {
    loanOfferRef: string
    /** Pre-Approval No. (PA-…), given when the bank pre-approves */
    preApprovalNo?: string | null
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
    /** What the QR encodes, from the bank */
    payload: string
    purpose: 'DOWN_PAYMENT' | 'ACCOUNT_VERIFICATION' | 'FULL_PAYMENT'
    amountPaisa: number
    status: QrStatus
    expiresAt: string
    scannedAt: string | null
    paidAt: string | null
    failureReason: string | null
    failureText: string | null
  }
  booking: null | {
    loanAccountNo: string | null
    bookedAt: string | null
    /** Delivery Order Invoice No., given when the loan is booked */
    deliveryInvoiceNo?: string | null
  }
  /**
   * The item sold, recorded with the down payment. `imei` holds the IMEI or serial number;
   * `label` says which (absent: IMEI). Optional in the demo: the store may skip it.
   */
  device: null | { imei: string; label?: DeviceLabel }
  /** The store sold it without the IMEI and agreed to pay Fintara's commission directly */
  deviceWaiver: DeviceWaiver | null
  /** The store settled the booked loan with the signed Delivery Order Invoice and the VAT bill */
  settlement: null | {
    settledAt: string
    settledBy: string
    doiFileName: string
    billFileName: string
  }
  rules: Rules
}

/** A store's agreement to sell without the IMEI: who, when, and the words they agreed to */
export interface DeviceWaiver {
  agreedAt: string
  agreedBy: string
  text: string
}

export interface LoanOutlet {
  id: string
  name: string
  branchId: string | null
  branchName: string | null
}

export interface ApplicationListItem {
  id: string
  reference: string
  paymentMethod?: PaymentMethod
  createdAt: string
  stage: Stage
  stageLabel: string
  status: LoanStatus
  storeName: string
  outlet?: LoanOutlet | null
  productName: string
  bank: { code: string; name: string; shortName: string }
  accountName: string
  mobileMasked: string
  /** Sold without the IMEI, on the store's agreement */
  soldWithoutImei: boolean
  tenure: number
  emiPaisa: number
  loanPaisa: number
  mrpPaisa: number
  loanOfferRef: string | null
  productId: string
  categoryName: string
  brand: string
  eligibilityNo: string | null
  preApprovalNo: string | null
  deliveryInvoiceNo: string | null
  settledAt: string | null
  /** The number for the stage reached: the Reference No. in Reports */
  ref: StageRef
}

/** The statuses Reports lists (settled loans are on Settlements instead) */
export type ListedStatus = 'DRAFT' | 'PRE_APPROVED' | 'APPROVED'

export interface ApplicationList {
  items: ApplicationListItem[]
  total: number
  /** How many match the other filters, in total and per status (for the status filter) */
  counts: Record<'ALL' | ListedStatus, number>
  page: number
  pageSize: number
}

/** Settlement periods (Digital Lending uses all but "month", as in the demo) */
export type SettlementRange = 'today' | 'yesterday' | '7d' | '15d' | '30d' | 'month'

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
  billFileName: string | null
  doiFileName: string | null
  /** The down payment paid by QR, which the bank also passes on */
  qrPaisa: number
  /** OneBNPL's service fee on the loan, and the VAT on that fee */
  serviceFeePaisa: number
  vatPaisa: number
  /** What the store receives: loan + QR down payment − service fee − VAT */
  settlementPaisa: number
}

export interface LoanSettlementList {
  items: LoanSettlement[]
  total: number
  /** Sums over every settlement that matches, not just this page */
  totalLoanPaisa: number
  totalSettlementPaisa: number
  page: number
  pageSize: number
}

/** EMI sales (booked loans) in one period */
export interface EmiSales {
  range: SettlementRange
  count: number
  /** What the customers paid for the items (MRP less any discount) */
  salesPaisa: number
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

/** Booked loans the bank hasn't settled to the store yet */
export interface SettlementDue {
  count: number
  loanPaisa: number
  settlementPaisa: number
  /** When the oldest of them was booked, or null when none are due */
  oldestBookedAt: string | null
}

export interface LoanSummary {
  today: LoanStats
  settlementDue: SettlementDue
  recent: ApplicationListItem[]
}

/** A sale by VCC: the product, the bank and plan, any discount and the outlet; no account details */
export interface NewVccSale {
  productId: string
  tenure: number
  bankId: string
  discountPaisa?: number
  outletId?: string
}

export interface NewApplication {
  productId: string
  tenure: number
  bankId: string
  accountNumber: string
  accountName: string
  mobile: string
  /** Off the MRP for this sale; the plan is worked out on what's left */
  discountPaisa?: number
  /** Where it's sold. An outlet manager's own is used when left out */
  outletId?: string
}
