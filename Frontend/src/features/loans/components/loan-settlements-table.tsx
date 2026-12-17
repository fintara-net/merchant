import { NoImeiBadge } from './no-imei-badge'
import { VccBadge } from './vcc-badge'
import { Link } from '@tanstack/react-router'
import type { ReactNode } from 'react'
import { Badge } from '@/components/ui/badge'
import { buttonVariants } from '@/components/ui/button'
import { SkeletonRows } from '@/components/ui/skeleton'
import { Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { formatMoney, formatTransactionDate } from '@/features/transactions'
import { PAYMENT_METHOD_LABELS, SETTLEMENT_STATE_LABELS } from '../labels'
import type { LoanSettlement } from '../types'
import { BankBadge } from './bank-badge'

/**
 * Settled (opens the settlement's details), or a Settle button that opens the settle page, as in
 * the demo. Without "Add" on Digital Lending, a "To settle" badge.
 */
function SettlementStatus({
  settlement: s,
  canSettle,
}: {
  settlement: LoanSettlement
  canSettle: boolean
}) {
  if (s.settlementState === 'SETTLED') {
    return (
      <Link
        to="/digital-lending/settlements/$applicationId"
        params={{ applicationId: s.id }}
        title={s.settledAt ? `Settled ${formatTransactionDate(s.settledAt)}` : undefined}
        className="rounded-full"
      >
        <Badge tone="success">{SETTLEMENT_STATE_LABELS.SETTLED}</Badge>
      </Link>
    )
  }
  if (!canSettle) {
    // Read-only users can still open the loan's settlement details
    return (
      <Link
        to="/digital-lending/settlements/$applicationId"
        params={{ applicationId: s.id }}
        className="rounded-full"
      >
        <Badge tone="warning">{SETTLEMENT_STATE_LABELS.PENDING}</Badge>
      </Link>
    )
  }
  return (
    <Link
      to="/digital-lending/settlements/$applicationId"
      params={{ applicationId: s.id }}
      className={buttonVariants({ size: 'sm' })}
    >
      Settle
    </Link>
  )
}

/** One row per approved loan: when it was approved, for whom, and what the store is settled */
export function LoanSettlementsTable({
  settlements,
  loading = false,
  firstNumber = 1,
  canSettle,
  empty,
}: {
  settlements: LoanSettlement[]
  loading?: boolean
  firstNumber?: number
  /** The user may settle loans ("Add" on Digital Lending) */
  canSettle: boolean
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
              <Th>Approved At</Th>
              <Th>Reference</Th>
              <Th>Customer</Th>
              <Th>Product</Th>
              <Th>Bank</Th>
              <Th>Mode</Th>
              <Th className="text-right">Tenure</Th>
              <Th className="text-right">Settlement</Th>
              <Th>Status</Th>
            </tr>
          </THead>
          <TBody>
            {loading ? (
              <SkeletonRows rows={8} columns={11} />
            ) : (
              settlements.map((s, i) => (
                <tr key={s.id}>
                  <Td className="text-muted">{firstNumber + i}</Td>
                  <Td>{formatTransactionDate(s.approvedAt)}</Td>
                  <Td>
                    {/* The Delivery Order Invoice No., with the Application No. under it */}
                    <Link
                      to="/digital-lending/settlements/$applicationId"
                      params={{ applicationId: s.id }}
                      className="block font-medium text-primary hover:underline"
                    >
                      {s.deliveryInvoiceNo ?? s.reference}
                    </Link>
                    <span className="block text-xs text-muted">{s.reference}</span>
                  </Td>
                  <Td className="max-w-44">
                    <span className="block truncate" title={s.accountName}>
                      {s.accountName || '–'}
                    </span>
                  </Td>
                  <Td className="max-w-52">
                    <span className="block truncate" title={s.productName}>
                      {s.productName}
                    </span>
                    {s.soldWithoutImei && <NoImeiBadge />}
                  </Td>
                  <Td>
                    <span className="inline-flex" title={s.bank.name}>
                      <BankBadge bank={s.bank} className="h-8 w-[72px] border border-border" />
                      <span className="sr-only">{s.bank.name}</span>
                    </span>
                  </Td>
                  <Td>{s.paymentMethod === 'VCC' ? <VccBadge /> : PAYMENT_METHOD_LABELS.LOAN}</Td>
                  <Td className="text-right">{`${s.tenure} months`}</Td>
                  <Td className="text-right font-semibold">{formatMoney(s.settlementPaisa)}</Td>
                  <Td>
                    <SettlementStatus settlement={s} canSettle={canSettle} />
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
            <BankBadge bank={s.bank} className="mt-0.5 h-8 w-16 border border-border" />
            <span className="min-w-0 flex-1">
              <span className="flex items-center gap-1.5">
                <span className="truncate font-medium">
                  {s.paymentMethod === 'VCC' ? s.productName : s.accountName}
                </span>
                {s.paymentMethod === 'VCC' && <VccBadge />}
              </span>
              <span className="mt-0.5 block truncate text-xs text-muted">
                {formatTransactionDate(s.approvedAt)}, {s.productName}
              </span>
              <span className="mt-0.5 block truncate text-xs text-muted">
                {s.deliveryInvoiceNo ?? s.reference}
              </span>
            </span>
            <span className="flex flex-col items-end gap-1.5">
              <span className="font-semibold">{formatMoney(s.settlementPaisa)}</span>
              <SettlementStatus settlement={s} canSettle={canSettle} />
            </span>
          </li>
        ))}
      </ul>
    </>
  )
}
