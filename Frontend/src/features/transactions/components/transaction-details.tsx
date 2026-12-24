import { Check, Copy, ReceiptText } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { cn } from '@/lib/utils'
import {
  amountClass,
  formatMoney,
  formatTenure,
  formatTransactionDate,
  maskCardNumber,
} from '../format'
import { hasRrn, PAYMENT_MODE_LABELS, type Transaction } from '../schemas'
import { TransactionStatusBadge } from './transactions-table'
import { copyText } from '@/lib/copy-text'

/**
 * One transaction laid out like a slip, in a side panel so the list stays where it was.
 * `transaction` null closes it.
 */
export function TransactionDetails({
  transaction,
  onClose,
  onReceipt,
  showBank = true,
}: {
  transaction: Transaction | null
  onClose: () => void
  /** Opens this transaction's receipt */
  onReceipt: (transaction: Transaction) => void
  showBank?: boolean
}) {
  const [copied, setCopied] = useState(false)
  const t = transaction

  const copyReference = async () => {
    if (!t) return
    // If copying isn't possible, the reference is on screen and selectable
    if (await copyText(t.rrn)) setCopied(true)
  }

  return (
    <Dialog
      variant="sheet"
      open={t !== null}
      onClose={() => {
        setCopied(false)
        onClose()
      }}
      title="Transaction details"
      description={t ? formatTransactionDate(t.createdAt) : undefined}
      footer={
        t && (
          <>
            <Button variant="outline" onClick={() => void copyReference()}>
              {copied ? <Check /> : <Copy />}
              {copied ? 'Copied' : 'Copy reference'}
            </Button>
            <Button variant="outline" onClick={() => onReceipt(t)}>
              <ReceiptText /> View receipt
            </Button>
          </>
        )
      }
    >
      {t && (
        <div className="flex flex-col gap-6">
          <div className="flex items-end justify-between gap-4 border-b-2 border-foreground/80 pb-4">
            <div>
              <p className="text-sm text-muted">Amount ({t.currency})</p>
              <p className={cn('text-2xl font-semibold', amountClass(t.status))}>
                {formatMoney(t.amount)}
              </p>
            </div>
            <TransactionStatusBadge status={t.status} />
          </div>

          <Section title="Where">
            <Row label="Store">{t.storeName}</Row>
            <Row label="Branch">{t.branchName ?? <NotLinked />}</Row>
            <Row label="Outlet">{t.outletName ?? <NotLinked />}</Row>
            {/* Details the transaction didn't carry are left out rather than shown blank */}
            {t.storeAddress && <Row label="Address">{t.storeAddress}</Row>}
            {t.terminalId && <Row label="Terminal ID">{t.terminalId}</Row>}
          </Section>

          <Section title="Payment">
            {hasRrn(t) && (
              <Row label="RRN / reference">
                <span className="select-all">{t.rrn}</span>
              </Row>
            )}
            {t.orderId && (
              <Row label="Order ID">
                <span className="select-all">{t.orderId}</span>
              </Row>
            )}
            {t.gatewayTransactionId && (
              <Row label="Gateway ID">
                <span className="select-all">{t.gatewayTransactionId}</span>
              </Row>
            )}
            {t.approvalCode && <Row label="Approval code">{t.approvalCode}</Row>}
            {t.cardNumber && (
              <Row label="Card">
                <span className="tracking-wide">{maskCardNumber(t.cardNumber)}</span>
              </Row>
            )}
            {showBank && t.bankName && <Row label="Issuing bank">{t.bankName}</Row>}
            <Row label="Payment mode">{PAYMENT_MODE_LABELS[t.paymentMode]}</Row>
            {t.tenureMonths > 0 && <Row label="Tenure">{formatTenure(t.tenureMonths)}</Row>}
          </Section>
        </div>
      )}
    </Dialog>
  )
}

/** No outlet: the transaction has no terminal ID, or its terminal isn't recorded */
function NotLinked() {
  return <span className="text-muted">Not linked to an outlet</span>
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section>
      <h3 className="mb-1 text-sm font-semibold">{title}</h3>
      <dl className="divide-y divide-rule">{children}</dl>
    </section>
  )
}

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="grid grid-cols-[9rem_1fr] gap-3 py-2 text-sm">
      <dt className="text-muted">{label}</dt>
      <dd className="min-w-0 break-words">{children}</dd>
    </div>
  )
}
