import { Eye, ReceiptText } from 'lucide-react'
import type { ComponentProps, ReactNode } from 'react'
import { Badge } from '@/components/ui/badge'
import { SkeletonRows } from '@/components/ui/skeleton'
import { Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import {
  amountClass,
  formatMoney,
  formatTenure,
  formatTransactionDate,
  maskCardNumber,
} from '../format'
import {
  PAYMENT_MODE_LABELS,
  placeOf,
  separateOrderId,
  TRANSACTION_STATUS_LABELS,
  type Transaction,
  type TransactionStatus,
} from '../schemas'

interface TransactionsTableProps {
  transactions: Transaction[]
  loading?: boolean
  /** Opens a transaction's details */
  onOpen: (transaction: Transaction) => void
  /** Opens a transaction's receipt */
  onReceipt: (transaction: Transaction) => void
  /** Row number of the first transaction on this page, for the S.N column */
  firstNumber?: number
  /** Hide the bank column, e.g. for bank users who only see their own bank */
  hideBankColumn?: boolean
  /** Shown instead of rows when there are none */
  empty: ReactNode
}

const STATUS_TONES: Record<TransactionStatus, ComponentProps<typeof Badge>['tone']> = {
  success: 'success',
  failed: 'danger',
  pending: 'warning',
  voided: 'neutral',
  reversed: 'neutral',
  refunded: 'neutral',
}

export function TransactionStatusBadge({ status }: { status: TransactionStatus }) {
  return <Badge tone={STATUS_TONES[status]}>{TRANSACTION_STATUS_LABELS[status]}</Badge>
}

/** A value the transaction didn't carry */
function Missing() {
  return <span className="text-muted">–</span>
}

/**
 * The transaction register, with the same columns as the previous dashboard. Status is
 * added so a voided or reversed sale never reads as money received.
 */
export function TransactionsTable({
  transactions,
  loading = false,
  onOpen,
  onReceipt,
  firstNumber = 1,
  hideBankColumn = false,
  empty,
}: TransactionsTableProps) {
  if (!loading && transactions.length === 0) return empty

  const columns = hideBankColumn ? 13 : 14

  return (
    <>
      {/* Tablet & desktop: register (scrolls sideways when the screen is narrow) */}
      <div className="hidden md:block">
        <Table className="whitespace-nowrap">
          <THead>
            <tr>
              <Th className="w-12">S.N</Th>
              <Th>Store Name</Th>
              <Th>Store Address</Th>
              <Th>TID</Th>
              <Th>RRN/Ref ID</Th>
              {!hideBankColumn && <Th>Bank Name</Th>}
              <Th>Card Number</Th>
              <Th>APPR Code</Th>
              <Th>Date &amp; Time</Th>
              <Th className="text-right">Amount (NPR)</Th>
              <Th>Tenure</Th>
              <Th>Payment Mode</Th>
              <Th>Status</Th>
              {/* Pinned to the right edge so the actions stay in view while the table scrolls */}
              <Th className="sticky right-0 bg-surface-sunken text-right shadow-[inset_1px_0_0_var(--rule)]">
                Action
              </Th>
            </tr>
          </THead>
          <TBody>
            {loading ? (
              <SkeletonRows rows={8} columns={columns} />
            ) : (
              transactions.map((t, index) => (
                <tr key={t.id}>
                  <Td className="text-muted">{firstNumber + index}</Td>
                  <Td className="max-w-52">
                    <span className="block truncate font-medium" title={t.storeName}>
                      {t.storeName}
                    </span>
                    {/* The outlet whose terminal took it; unknown when the TID is missing or unrecorded */}
                    <span
                      className="block truncate text-xs text-muted"
                      title={placeOf(t) ?? 'No outlet linked to this terminal'}
                    >
                      {placeOf(t) ?? 'No outlet'}
                    </span>
                  </Td>
                  <Td className="max-w-48 truncate" title={t.storeAddress || undefined}>
                    {t.storeAddress || <Missing />}
                  </Td>
                  <Td>{t.terminalId || <Missing />}</Td>
                  <Td>
                    {t.rrn}
                    {separateOrderId(t) && (
                      <span className="block text-xs text-muted">Order {separateOrderId(t)}</span>
                    )}
                  </Td>
                  {!hideBankColumn && <Td>{t.bankName || <Missing />}</Td>}
                  <Td className="tracking-wide">
                    {t.cardNumber ? maskCardNumber(t.cardNumber) : <Missing />}
                  </Td>
                  <Td>{t.approvalCode || <Missing />}</Td>
                  <Td>{formatTransactionDate(t.createdAt)}</Td>
                  <Td className={cn('text-right', amountClass(t.status))}>
                    {formatMoney(t.amount)}
                    {t.currency !== 'NPR' && ` ${t.currency}`}
                  </Td>
                  <Td>{t.tenureMonths > 0 ? formatTenure(t.tenureMonths) : <Missing />}</Td>
                  <Td>{PAYMENT_MODE_LABELS[t.paymentMode]}</Td>
                  <Td>
                    <TransactionStatusBadge status={t.status} />
                  </Td>
                  <Td className="sticky right-0 bg-surface py-1.5 text-right shadow-[inset_1px_0_0_var(--rule)]">
                    <span className="inline-flex gap-1">
                      <ActionButton title="View" label={`View ${t.rrn}`} onClick={() => onOpen(t)}>
                        <Eye />
                      </ActionButton>
                      <ActionButton
                        title="View receipt"
                        label={`View receipt for ${t.rrn}`}
                        onClick={() => onReceipt(t)}
                      >
                        <ReceiptText />
                      </ActionButton>
                    </span>
                  </Td>
                </tr>
              ))
            )}
          </TBody>
        </Table>
      </div>

      {/* Phone: one row per payment; the receipt opens from its details */}
      <ul className="divide-y divide-rule md:hidden">
        {loading
          ? null
          : transactions.map((t) => (
              <li key={t.id}>
                <button
                  type="button"
                  onClick={() => onOpen(t)}
                  className="flex w-full items-start gap-3 px-4 py-3 text-left hover:bg-accent/60"
                >
                  <span className="min-w-0 flex-1">
                    <span className="block truncate font-medium">{t.storeName}</span>
                    {placeOf(t) && (
                      <span className="block truncate text-xs text-muted">{placeOf(t)}</span>
                    )}
                    <span className="mt-0.5 block text-xs text-muted">
                      {formatTransactionDate(t.createdAt)}, {t.rrn}
                    </span>
                  </span>
                  <span className="flex flex-col items-end gap-1">
                    <span className={amountClass(t.status)}>{formatMoney(t.amount)}</span>
                    <TransactionStatusBadge status={t.status} />
                  </span>
                </button>
              </li>
            ))}
      </ul>
    </>
  )
}

function ActionButton({
  title,
  label,
  onClick,
  children,
}: {
  /** Short tooltip */
  title: string
  /** Full name for screen readers, naming the transaction */
  label: string
  onClick: () => void
  children: ReactNode
}) {
  return (
    <button
      type="button"
      aria-label={label}
      title={title}
      onClick={onClick}
      className="inline-flex size-8 items-center justify-center rounded-md text-muted hover:bg-accent hover:text-foreground focus-visible:outline-2 focus-visible:outline-primary [&_svg]:size-4"
    >
      {children}
    </button>
  )
}
