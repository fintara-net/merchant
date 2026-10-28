import { useQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { Download } from 'lucide-react'
import { PageHeader } from '@/components/layout/page-header'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { Pagination } from '@/components/ui/pagination'
import { Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { Can, PERMISSIONS, requirePermission } from '@/features/permissions'
import {
  transactionStatusSchema,
  transactionsQueryOptions,
  type TransactionStatus,
} from '@/features/transactions/api'
import { listSearchSchema } from '@/lib/schemas'
import { formatDateTime, formatMoney } from '@/lib/utils'

export const Route = createFileRoute('/_app/transactions/')({
  validateSearch: listSearchSchema.extend({ status: transactionStatusSchema.optional() }),
  beforeLoad: ({ context }) =>
    requirePermission(context.queryClient, PERMISSIONS.TRANSACTIONS_READ),
  loaderDeps: ({ search }) => search,
  loader: ({ context, deps }) =>
    context.queryClient.ensureQueryData(transactionsQueryOptions(deps)),
  component: TransactionsPage,
})

const STATUS_TONE = {
  completed: 'success',
  pending: 'warning',
  failed: 'danger',
  reversed: 'neutral',
} as const satisfies Record<TransactionStatus, string>

function TransactionsPage() {
  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const { data, isFetching } = useQuery(transactionsQueryOptions(search))

  return (
    <>
      <PageHeader
        title="Transactions"
        description="All card transactions across issuing banks."
        actions={
          <Can permission={PERMISSIONS.TRANSACTIONS_EXPORT}>
            <Button variant="outline">
              <Download className="size-4" /> Export
            </Button>
          </Can>
        }
      />
      <div className="mb-4 flex flex-wrap gap-2">
        {(['all', ...transactionStatusSchema.options] as const).map((s) => (
          <Button
            key={s}
            size="sm"
            variant={(search.status ?? 'all') === s ? 'primary' : 'outline'}
            onClick={() =>
              navigate({ search: { status: s === 'all' ? undefined : s, page: undefined } })
            }
            className="capitalize"
          >
            {s}
          </Button>
        ))}
      </div>
      <Card className={isFetching ? 'opacity-70 transition-opacity' : undefined}>
        <Table>
          <THead>
            <tr>
              <Th>Reference</Th>
              <Th>Issuing bank</Th>
              <Th>Status</Th>
              <Th className="text-right">Amount</Th>
              <Th>Date</Th>
            </tr>
          </THead>
          <TBody>
            {data?.items.map((t) => (
              <tr key={t.id}>
                <Td className="font-mono text-xs">{t.reference}</Td>
                <Td>{t.issuingBankName}</Td>
                <Td>
                  <Badge tone={STATUS_TONE[t.status]} className="capitalize">
                    {t.status}
                  </Badge>
                </Td>
                <Td className="text-right tabular-nums">{formatMoney(t.amount, t.currency)}</Td>
                <Td className="text-muted">{formatDateTime(t.createdAt)}</Td>
              </tr>
            ))}
          </TBody>
        </Table>
        {data && (
          <Pagination
            page={data.page}
            pageSize={data.pageSize}
            total={data.total}
            onPageChange={(page) => navigate({ search: (prev) => ({ ...prev, page }) })}
          />
        )}
      </Card>
    </>
  )
}
