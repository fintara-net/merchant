import { Link } from '@tanstack/react-router'
import { ArrowRight, Landmark } from 'lucide-react'
import type { ReactNode } from 'react'
import { buttonVariants } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { formatTransactionDate } from '@/features/transactions'
import { rs } from '../format'
import type { ApplicationListItem } from '../types'
import { BankBadge } from './bank-badge'
import { LoanStatusBadge } from './loan-status-badge'

/** Under the status: when it was settled, that it waits for settlement, or where it is */
function statusNote(a: ApplicationListItem) {
  if (a.status === 'SETTLED' && a.settledAt) {
    return `Settled on ${formatTransactionDate(a.settledAt)}`
  }
  if (a.status === 'APPROVED') return 'Loan booked, waiting for settlement'
  return a.stageLabel
}

/**
 * One application from Reports, in a side panel on the right so the list stays where it was.
 * `application` null closes it. Once booked, it links to the settlement for everyone who sees
 * Reports ("Settle" only with "Add" on Digital Lending). `canOpen` ("Add") also links to the
 * application itself.
 */
export function ApplicationDetailsSheet({
  application: a,
  onClose,
  canOpen,
}: {
  application: ApplicationListItem | null
  onClose: () => void
  canOpen: boolean
}) {
  const settleable = a && (a.status === 'APPROVED' || a.status === 'SETTLED')
  // Settling needs "Add"; everyone else can still open the settlement to see where it is
  const settleLabel = a?.status === 'APPROVED' && canOpen ? 'Settle' : 'View settlement'
  return (
    <Dialog
      variant="sheet"
      open={a !== null}
      onClose={onClose}
      title="Application details"
      description={a ? formatTransactionDate(a.createdAt) : undefined}
      footer={
        a &&
        (canOpen || settleable) && (
          <>
            {settleable && (
              <Link
                to="/digital-lending/settlements/$applicationId"
                params={{ applicationId: a.id }}
                className={buttonVariants({ variant: 'outline' })}
              >
                <Landmark aria-hidden />
                {settleLabel}
              </Link>
            )}
            {canOpen && (
              <Link
                to="/digital-lending/loans/applications/$applicationId"
                params={{ applicationId: a.id }}
                className={buttonVariants()}
              >
                Open application
                <ArrowRight aria-hidden />
              </Link>
            )}
          </>
        )
      }
    >
      {a && (
        <div className="flex flex-col gap-6">
          <div className="flex items-end justify-between gap-4 border-b-2 border-foreground/80 pb-4">
            <div>
              <p className="text-sm text-muted">EMI Loan Amount (NPR)</p>
              <p className="text-2xl font-semibold tabular-nums">{rs(a.loanPaisa)}</p>
            </div>
            <div className="text-right">
              <LoanStatusBadge status={a.status} />
              <p className="mt-1 text-xs text-muted">{statusNote(a)}</p>
            </div>
          </div>

          <Section title="References">
            <Row label="Application No.">{a.reference}</Row>
            <Row label="Loan Eligibility No.">{a.eligibilityNo ?? <NotYet />}</Row>
            <Row label="Pre-Approval No.">{a.preApprovalNo ?? <NotYet />}</Row>
            <Row label="DOI No.">{a.deliveryInvoiceNo ?? <NotYet />}</Row>
          </Section>

          <Section title="Customer">
            <Row label="Name">{a.accountName}</Row>
            <Row label="Mobile">{a.mobileMasked}</Row>
          </Section>

          <Section title="Product">
            <Row label="Product">{a.productName}</Row>
            <Row label="Category">{a.categoryName}</Row>
            <Row label="Brand">{a.brand}</Row>
            <Row label="MRP">{rs(a.mrpPaisa)}</Row>
          </Section>

          <Section title="Loan">
            <Row label="Bank">
              <span className="inline-flex items-center gap-2">
                <BankBadge bank={a.bank} className="h-7 w-16 border border-border" />
                {a.bank.name}
              </span>
            </Row>
            <Row label="EMI Loan Amount">{rs(a.loanPaisa)}</Row>
            <Row label="Number of EMIs">{a.tenure}</Row>
            <Row label="Monthly Installment">{rs(a.emiPaisa)}</Row>
          </Section>

          <Section title="Store">
            <Row label="Store">{a.storeName}</Row>
            {a.outlet && (
              <Row label="Outlet">
                {a.outlet.branchName ? `${a.outlet.branchName} · ${a.outlet.name}` : a.outlet.name}
              </Row>
            )}
          </Section>
        </div>
      )}
    </Dialog>
  )
}

function NotYet() {
  return <span className="text-muted">Not issued yet</span>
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
    <div className="grid grid-cols-[9.5rem_1fr] gap-3 py-2 text-sm">
      <dt className="text-muted">{label}</dt>
      <dd className="min-w-0 font-medium break-words tabular-nums">{children}</dd>
    </div>
  )
}
