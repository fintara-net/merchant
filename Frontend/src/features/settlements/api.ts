import { keepPreviousData, queryOptions } from '@tanstack/react-query'
import { DEFAULT_DATE_RANGE, DEFAULT_PAGE_SIZE } from '@/features/transactions'
import { api } from '@/lib/api-client'
import { paginated } from '@/lib/schemas'
import { settlementSchema, type SettlementSearch } from './schemas'

/**
 * Settlements in the period. Like transactions, the backend limits merchant users to their
 * own merchant whatever the browser sends; bank users get none, since settlements carry no bank.
 */
export const settlementsQueryOptions = (search: SettlementSearch) =>
  queryOptions({
    queryKey: ['settlements', search] as const,
    queryFn: ({ signal }) =>
      api.get('/settlements', paginated(settlementSchema), {
        signal,
        query: {
          range: search.range ?? DEFAULT_DATE_RANGE,
          status: search.status,
          merchant: search.merchant,
          branch: search.branch,
          outlet: search.outlet,
          page: search.page ?? 1,
          pageSize: search.pageSize ?? DEFAULT_PAGE_SIZE,
        },
      }),
    placeholderData: keepPreviousData,
  })
