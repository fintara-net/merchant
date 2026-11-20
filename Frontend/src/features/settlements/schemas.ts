import { z } from 'zod'
import { DATE_RANGES } from '@/features/transactions'

/** A settlement is a terminal closing its batch: the batch's sales are submitted for payment */
export const SETTLEMENT_STATUSES = ['approved', 'declined', 'failed'] as const
export type SettlementStatus = (typeof SETTLEMENT_STATUSES)[number]
export const SETTLEMENT_STATUS_LABELS: Record<SettlementStatus, string> = {
  approved: 'Approved',
  declined: 'Declined',
  failed: 'Failed',
}

/** URL search params for /settlements; unknown values are dropped instead of failing */
export const settlementSearchSchema = z.object({
  range: z.enum(DATE_RANGES).optional().catch(undefined),
  status: z.enum(SETTLEMENT_STATUSES).optional().catch(undefined),
  merchant: z.string().optional().catch(undefined),
  /** A branch's or an outlet's id: only settlements from its terminals */
  branch: z.string().optional().catch(undefined),
  outlet: z.string().optional().catch(undefined),
  page: z.number().int().positive().optional().catch(undefined),
  pageSize: z.number().int().positive().max(100).optional().catch(undefined),
})
export type SettlementSearch = z.infer<typeof settlementSearchSchema>

export const settlementSchema = z.object({
  id: z.string(),
  storeName: z.string(),
  terminalId: z.string(),
  batchNumber: z.string(),
  rrn: z.string(),
  /** Minor units (paisa) */
  amount: z.number().int(),
  currency: z.string(),
  transactionCount: z.number().int(),
  status: z.enum(SETTLEMENT_STATUSES),
  message: z.string(),
  settledAt: z.string(),
  /** Null when the terminal isn't recorded for the merchant */
  outletName: z.string().nullable(),
  branchName: z.string().nullable(),
})
export type Settlement = z.infer<typeof settlementSchema>
