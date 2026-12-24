import { keepPreviousData, queryOptions } from '@tanstack/react-query'
import { z } from 'zod'
import { DATE_RANGES, DEFAULT_DATE_RANGE, TRANSACTION_STATUSES } from '@/features/transactions'
import { api } from '@/lib/api-client'

/** Not online payments: the server leaves them out of the totals */
const OVERVIEW_MODES = ['card', 'qr'] as const

/** Amounts are in minor units (paisa) */
const amount = z.object({ count: z.number().int(), amount: z.number().int() })

export const overviewSchema = z.object({
  range: z.enum(DATE_RANGES),
  /** "hour" for a single day, otherwise "day" */
  bucket: z.enum(['hour', 'day']),
  currency: z.string(),
  successful: amount,
  statuses: z.record(z.enum(TRANSACTION_STATUSES), amount),
  modes: z.record(z.enum(OVERVIEW_MODES), amount),
  /** Every hour or day of the period, quiet ones included; start is Nepal Time */
  series: z.array(
    z.object({ start: z.string(), count: z.number().int(), amount: z.number().int() }),
  ),
  topOutlets: z.array(
    z.object({
      terminalId: z.string(),
      storeName: z.string(),
      outletName: z.string().nullable(),
      branchName: z.string().nullable(),
      count: z.number().int(),
      amount: z.number().int(),
    }),
  ),
})
export type Overview = z.infer<typeof overviewSchema>

export const overviewSearchSchema = z.object({
  range: z.enum(DATE_RANGES).optional().catch(undefined),
  merchant: z.string().optional().catch(undefined),
})
export type OverviewSearch = z.infer<typeof overviewSearchSchema>

/** The backend limits bank and merchant users to their own organisation */
export const overviewQueryOptions = (search: OverviewSearch) =>
  queryOptions({
    queryKey: ['overview', search] as const,
    queryFn: ({ signal }) =>
      api.get('/overview', overviewSchema, {
        signal,
        query: { range: search.range ?? DEFAULT_DATE_RANGE, merchant: search.merchant },
      }),
    placeholderData: keepPreviousData,
  })
