import { Gift, SearchX } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { formatDateTime } from '@/lib/utils'
import { formatRupees } from '../attempt'
import type { RewardIssuance } from '../schemas'
import { RewardStatusBadge } from './reward-status-badge'

interface IssuancesTableProps {
  issuances: RewardIssuance[]
  onOpen: (issuance: RewardIssuance) => void
  /** The bank column: only for the super admin, who sees every bank */
  showBank: boolean
  /** Set when filters hide every issuance */
  onClearFilters?: () => void
}

const customer = (r: RewardIssuance) => r.mobileNumber ?? r.customerReference ?? '—'
const value = (r: RewardIssuance) => (r.amount !== null ? formatRupees(r.amount) : '—')

export function IssuancesTable({
  issuances,
  onOpen,
  showBank,
  onClearFilters,
}: IssuancesTableProps) {
  if (issuances.length === 0) {
    return onClearFilters ? (
      <EmptyState
        icon={<SearchX />}
        title="No rewards match these filters"
        description="Try another status or search, or clear the filters."
        action={
          <Button variant="outline" onClick={onClearFilters}>
            Clear filters
          </Button>
        }
      />
    ) : (
      <EmptyState
        icon={<Gift />}
        title="No rewards issued yet"
        description="Rewards appear here as they are issued, including ones that failed."
      />
    )
  }

  return (
    <>
      {/* Tablet & desktop: table */}
      <div className="hidden md:block">
        <Table>
          <THead>
            <tr>
              <Th>Requested</Th>
              <Th>Reward</Th>
              {showBank && <Th>Bank</Th>}
              <Th>Customer</Th>
              <Th className="text-right">Value</Th>
              <Th>Status</Th>
              <Th>Issued by</Th>
            </tr>
          </THead>
          <TBody>
            {issuances.map((r) => (
              <tr key={r.id}>
                <Td className="whitespace-nowrap">{formatDateTime(r.createdAt)}</Td>
                <Td>
                  <button
                    type="button"
                    className="text-left font-medium text-primary hover:underline"
                    onClick={() => onOpen(r)}
                  >
                    {r.productName}
                  </button>
                </Td>
                {showBank && <Td>{r.bankName}</Td>}
                <Td className="tracking-wide">{customer(r)}</Td>
                <Td className="text-right tabular-nums">{value(r)}</Td>
                <Td>
                  <RewardStatusBadge status={r.status} />
                </Td>
                <Td className="text-muted">{r.issuedBy}</Td>
              </tr>
            ))}
          </TBody>
        </Table>
      </div>

      {/* Phone: one row per issuance */}
      <ul className="divide-y divide-rule md:hidden">
        {issuances.map((r) => (
          <li key={r.id}>
            <button
              type="button"
              className="flex w-full items-center gap-3 px-4 py-3 text-left"
              onClick={() => onOpen(r)}
            >
              <div className="min-w-0 flex-1">
                <p className="truncate font-medium">{r.productName}</p>
                <p className="mt-0.5 truncate text-xs text-muted">
                  {formatDateTime(r.createdAt)} · {customer(r)}
                  {showBank && ` · ${r.bankName}`}
                </p>
              </div>
              <div className="flex flex-col items-end gap-1">
                <span className="text-sm tabular-nums">{value(r)}</span>
                <RewardStatusBadge status={r.status} />
              </div>
            </button>
          </li>
        ))}
      </ul>
    </>
  )
}
