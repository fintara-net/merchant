import type { ComponentProps, ReactNode } from 'react'
import { Badge } from '@/components/ui/badge'
import { SkeletonRows } from '@/components/ui/skeleton'
import { Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { formatMoney, formatTransactionDate } from '@/features/transactions'
import { cn } from '@/lib/utils'
import { SETTLEMENT_STATUS_LABELS, type Settlement, type SettlementStatus } from '../schemas'

const TONES: Record<SettlementStatus, ComponentProps<typeof Badge>['tone']> = {
  approved: 'success',
  declined: 'danger',
  failed: 'danger',
}

const place = (s: Settlement) =>
  s.outletName ? [s.outletName, s.branchName].filter(Boolean).join(', ') : null

/** One row per terminal batch that closed: when, where, how many sales and how much */
export function SettlementsTable({
  settlements,
  loading = false,
  firstNumber = 1,
  empty,
}: {
  settlements: Settlement[]
  loading?: boolean
  firstNumber?: number
  empty: ReactNode
}) {
  if (!loading && settlements.length === 0) return empty

  return (
    <>
      {/* Tablet & desktop */}
      <div className="hidden md:block">
        <Table className="whitespace-nowrap">
          <THead>
            <tr>
              <Th className="w-12">S.N</Th>
              <Th>Settled at</Th>
              <Th>Store Name</Th>
              <Th>TID</Th>
              <Th>Batch</Th>
              <Th>RRN</Th>
              <Th className="text-right">Sales</Th>
              <Th className="text-right">Amount (NPR)</Th>
              <Th>Status</Th>
            </tr>
          </THead>
          <TBody>
            {loading ? (
              <SkeletonRows rows={8} columns={9} />
            ) : (
              settlements.map((s, i) => (
                <tr key={s.id}>
                  <Td className="text-muted">{firstNumber + i}</Td>
                  <Td>{formatTransactionDate(s.settledAt)}</Td>
                  <Td className="max-w-52">
                    <span className="block truncate font-medium" title={s.storeName}>
                      {s.storeName}
                    </span>
                    <span className="block truncate text-xs text-muted">
                      {place(s) ?? 'No outlet'}
                    </span>
                  </Td>
                  <Td>{s.terminalId}</Td>
                  <Td>{s.batchNumber}</Td>
                  <Td>{s.rrn || <span className="text-muted">–</span>}</Td>
                  <Td className="text-right">{s.transactionCount}</Td>
                  <Td
                    className={cn(
                      'text-right',
                      s.status === 'approved' ? 'font-semibold' : 'text-muted line-through',
                    )}
                  >
                    {formatMoney(s.amount)}
                  </Td>
                  <Td>
                    <Badge tone={TONES[s.status]} title={s.message || undefined}>
                      {SETTLEMENT_STATUS_LABELS[s.status]}
                    </Badge>
                  </Td>
                </tr>
              ))
            )}
          </TBody>
        </Table>
      </div>

      {/* Phone */}
      <ul className="divide-y divide-rule md:hidden">
        {settlements.map((s) => (
          <li key={s.id} className="flex items-start gap-3 px-4 py-3">
            <span className="min-w-0 flex-1">
              <span className="block truncate font-medium">{s.storeName}</span>
              <span className="mt-0.5 block text-xs text-muted">
                {formatTransactionDate(s.settledAt)}, batch {s.batchNumber}, {s.transactionCount}{' '}
                {s.transactionCount === 1 ? 'sale' : 'sales'}
              </span>
            </span>
            <span className="flex flex-col items-end gap-1">
              <span
                className={s.status === 'approved' ? 'font-semibold' : 'text-muted line-through'}
              >
                {formatMoney(s.amount)}
              </span>
              <Badge tone={TONES[s.status]}>{SETTLEMENT_STATUS_LABELS[s.status]}</Badge>
            </span>
          </li>
        ))}
      </ul>
    </>
  )
}
