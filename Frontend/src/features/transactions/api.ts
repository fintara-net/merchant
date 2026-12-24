import { keepPreviousData, queryOptions } from '@tanstack/react-query'
import { api } from '@/lib/api-client'
import {
  DEFAULT_DATE_RANGE,
  DEFAULT_PAGE_SIZE,
  transactionPageSchema,
  type TransactionSearch,
} from './schemas'

/**
 * The transactions list. The backend applies the bank or merchant restriction from the
 * signed-in user, whatever `bank`/`merchant` the browser sends.
 */
/** The filters as the API reads them (also used by the export) */
const filtersOf = (search: TransactionSearch) => ({
  range: search.range ?? DEFAULT_DATE_RANGE,
  status: search.status,
  mode: search.mode,
  bank: search.bank,
  merchant: search.merchant,
  branch: search.branch,
  outlet: search.outlet,
  searchBy: search.q ? (search.searchBy ?? 'tid') : undefined,
  q: search.q,
})

/** How often an open list is read again */
const REFRESH_MS = 15_000

export const transactionsQueryOptions = (search: TransactionSearch) =>
  queryOptions({
    queryKey: ['transactions', search] as const,
    queryFn: ({ signal }) =>
      api.get('/transactions', transactionPageSchema, {
        signal,
        query: {
          ...filtersOf(search),
          page: search.page ?? 1,
          pageSize: search.pageSize ?? DEFAULT_PAGE_SIZE,
        },
      }),
    placeholderData: keepPreviousData,
    // New payments appear, and pending ones settle, without a reload. Pauses while the tab is hidden.
    refetchInterval: REFRESH_MS,
  })

/** Every transaction matching the filters (not just this page), as an Excel workbook */
export const exportTransactions = (search: TransactionSearch) =>
  api.download('/transactions/export', { query: filtersOf(search) })
