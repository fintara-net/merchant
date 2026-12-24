import { Printer } from 'lucide-react'
import type { ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { cn } from '@/lib/utils'
import { formatMoney, formatTenure, formatTransactionDate, maskCardNumber } from '../format'
import {
  hasRrn,
  PAYMENT_MODE_LABELS,
  placeOf,
  TRANSACTION_STATUS_LABELS,
  type Transaction,
} from '../schemas'

/**
 * A payment slip built from the transaction's own details, like the one the terminal prints.
 * The transactions API doesn't send a receipt; everything here comes from the transaction.
 */
export function TransactionReceipt({
  transaction,
  onClose,
  showBank = true,
}: {
  transaction: Transaction | null
  onClose: () => void
  showBank?: boolean
}) {
  const t = transaction

  // Print only the slip: index.css hides the rest of the page while this attribute is set
  const print = () => {
    const root = document.documentElement
    root.dataset.printReceipt = ''
    const done = () => {
      delete root.dataset.printReceipt
      window.removeEventListener('afterprint', done)
    }
    window.addEventListener('afterprint', done)
    window.print()
  }

  return (
    <Dialog open={t !== null} onClose={onClose} title="Receipt" className="max-w-sm">
      {t && (
        <div className="flex flex-col gap-5">
          <div className="receipt-print rounded-md border border-border bg-surface px-5 py-6 font-mono text-sm">
            <div className="text-center">
              <p className="text-base font-semibold">{t.storeName}</p>
              {placeOf(t) && <p>{placeOf(t)}</p>}
              {t.storeAddress && <p className="text-muted">{t.storeAddress}</p>}
            </div>

            <Dashes />
            <Line label="Date & time">{formatTransactionDate(t.createdAt)}</Line>
            {t.terminalId && <Line label="TID">{t.terminalId}</Line>}
            {hasRrn(t) && <Line label="RRN/Ref ID">{t.rrn}</Line>}
            {t.orderId && <Line label="Order ID">{t.orderId}</Line>}
            {t.gatewayTransactionId && <Line label="Gateway ID">{t.gatewayTransactionId}</Line>}
            {t.approvalCode && <Line label="APPR code">{t.approvalCode}</Line>}

            <Dashes />
            <Line label="Payment mode">{PAYMENT_MODE_LABELS[t.paymentMode]}</Line>
            {t.cardNumber && <Line label="Card">{maskCardNumber(t.cardNumber)}</Line>}
            {showBank && t.bankName && <Line label="Bank">{t.bankName}</Line>}
            {t.tenureMonths > 0 && <Line label="Tenure">{formatTenure(t.tenureMonths)}</Line>}

            <Dashes />
            <div className="flex items-baseline justify-between gap-4">
              <span className="font-semibold">AMOUNT {t.currency}</span>
              <span
                className={cn(
                  'text-lg font-semibold',
                  t.status !== 'success' && t.status !== 'pending' && 'line-through',
                )}
              >
                {formatMoney(t.amount)}
              </span>
            </div>
            <p className="mt-3 text-center font-semibold tracking-widest uppercase">
              {TRANSACTION_STATUS_LABELS[t.status]}
            </p>
          </div>

          <div className="flex justify-end gap-2">
            <Button variant="outline" onClick={onClose}>
              Close
            </Button>
            <Button onClick={print}>
              <Printer /> Print
            </Button>
          </div>
        </div>
      )}
    </Dialog>
  )
}

function Dashes() {
  return <div aria-hidden className="my-3 border-t border-dashed border-foreground/40" />
}

function Line({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex justify-between gap-4 py-0.5">
      <span className="text-muted">{label}</span>
      <span className="text-right break-all">{children}</span>
    </div>
  )
}
