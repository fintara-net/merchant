import { z } from 'zod'
import { paginated } from '@/lib/schemas'

// ── Filter options ────────────────────────────────────────────
// Change values/labels here only. Keep the values in sync with what the API returns.

export const DATE_RANGES = ['today', 'yesterday', '7d', '30d', 'month'] as const
export type DateRange = (typeof DATE_RANGES)[number]
export const DATE_RANGE_LABELS: Record<DateRange, string> = {
  today: 'Today',
  yesterday: 'Yesterday',
  '7d': 'Last 7 days',
  '30d': 'Last 30 days',
  month: 'This month',
}
export const DEFAULT_DATE_RANGE: DateRange = '7d'

/**
 * A sale's final status, after any void, reversal or refund. Only `success` moved money
 * to the merchant, so only it counts towards totals.
 */
export const TRANSACTION_STATUSES = [
  'success',
  'failed',
  'pending',
  'voided',
  'reversed',
  'refunded',
] as const
export type TransactionStatus = (typeof TRANSACTION_STATUSES)[number]
export const TRANSACTION_STATUS_LABELS: Record<TransactionStatus, string> = {
  success: 'Successful',
  failed: 'Failed',
  pending: 'Pending',
  voided: 'Voided',
  reversed: 'Reversed',
  refunded: 'Refunded',
}

/** `online`: paid on the gateway's checkout, which doesn't record whether it was by card or QR */
export const PAYMENT_MODES = ['card', 'qr', 'online'] as const
export type PaymentMode = (typeof PAYMENT_MODES)[number]
export const PAYMENT_MODE_LABELS: Record<PaymentMode, string> = {
  card: 'Card',
  qr: 'QR',
  online: 'Online',
}

/**
 * Whether the list holds online payments: `off` when the server isn't set up to read them,
 * `unavailable` when it is but couldn't, so the list and its total leave them out.
 */
export const ONLINE_PAYMENTS_STATUSES = ['off', 'available', 'unavailable'] as const
export type OnlinePaymentsStatus = (typeof ONLINE_PAYMENTS_STATUSES)[number]

export const SEARCH_FIELDS = ['tid', 'rrn', 'card', 'store'] as const
export type SearchField = (typeof SEARCH_FIELDS)[number]
export const SEARCH_FIELD_LABELS: Record<SearchField, string> = {
  tid: 'Terminal ID',
  rrn: 'RRN / reference',
  card: 'Card number',
  store: 'Store name',
}

export const SEARCH_FIELD_PLACEHOLDERS: Record<SearchField, string> = {
  tid: 'Enter terminal ID',
  rrn: 'Enter RRN or reference',
  card: 'Enter card number',
  store: 'Enter store name',
}

export const PAGE_SIZES = [10, 25, 50] as const
export const DEFAULT_PAGE_SIZE = 10

/**
 * URL search params for /transactions — filters survive refresh and can be shared.
 * `.catch(undefined)` drops unknown values (e.g. an old link) instead of showing an error page.
 */
export const transactionSearchSchema = z.object({
  range: z.enum(DATE_RANGES).optional().catch(undefined),
  status: z.enum(TRANSACTION_STATUSES).optional().catch(undefined),
  mode: z.enum(PAYMENT_MODES).optional().catch(undefined),
  /** Issuing bank id */
  bank: z.string().optional().catch(undefined),
  /** Merchant id */
  merchant: z.string().optional().catch(undefined),
  /** A branch's or an outlet's id: only transactions from its terminals */
  branch: z.string().optional().catch(undefined),
  outlet: z.string().optional().catch(undefined),
  searchBy: z.enum(SEARCH_FIELDS).optional().catch(undefined),
  q: z.string().optional().catch(undefined),
  page: z.number().int().positive().optional().catch(undefined),
  pageSize: z.number().int().positive().max(100).optional().catch(undefined),
})
export type TransactionSearch = z.infer<typeof transactionSearchSchema>

// ── Transaction row ───────────────────────────────────────────

export const transactionSchema = z.object({
  id: z.string(),
  storeName: z.string(),
  storeAddress: z.string(),
  terminalId: z.string(),
  rrn: z.string(),
  bankName: z.string(),
  /** Must already be masked by the API, e.g. 451132******5037 */
  cardNumber: z.string(),
  approvalCode: z.string(),
  createdAt: z.string(),
  /** Minor units (paisa) to avoid floating-point errors */
  amount: z.number().int(),
  currency: z.string().length(3),
  tenureMonths: z.number().int(),
  paymentMode: z.enum(PAYMENT_MODES),
  status: z.enum(TRANSACTION_STATUSES),
  /**
   * The outlet and branch whose terminal took the payment. Null when the transaction has no
   * terminal ID, or its terminal isn't recorded for the merchant (older servers leave them out).
   */
  outletId: z
    .string()
    .nullish()
    .transform((v) => v ?? null),
  outletName: z
    .string()
    .nullish()
    .transform((v) => v ?? null),
  branchId: z
    .string()
    .nullish()
    .transform((v) => v ?? null),
  branchName: z
    .string()
    .nullish()
    .transform((v) => v ?? null),
  /** Online payments only: the shop's order number, also used as `rrn` when there is no RRN */
  orderId: z
    .string()
    .nullish()
    .transform((v) => v ?? null),
  /** Online payments only: the payment gateway's own reference */
  gatewayTransactionId: z
    .string()
    .nullish()
    .transform((v) => v ?? null),
})
export type Transaction = z.infer<typeof transactionSchema>

export const transactionPageSchema = paginated(transactionSchema).extend({
  // Older servers leave it out
  onlinePayments: z.enum(ONLINE_PAYMENTS_STATUSES).catch('off'),
})

/** The order number, unless it already stands in for a missing RRN */
export const separateOrderId = (t: Pick<Transaction, 'orderId' | 'rrn'>) =>
  t.orderId !== null && t.orderId !== t.rrn ? t.orderId : null

/** What the reference is: an RRN, or the order number of an online payment without one */
export const hasRrn = (t: Pick<Transaction, 'orderId' | 'rrn'>) => t.rrn !== t.orderId

/** "New Road, Kathmandu" when the outlet is known */
export const placeOf = (t: Pick<Transaction, 'outletName' | 'branchName'>) =>
  t.outletName ? [t.outletName, t.branchName].filter(Boolean).join(', ') : null
