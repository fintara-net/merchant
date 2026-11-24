import { createFileRoute, Link, useNavigate } from '@tanstack/react-router'
import { QRCodeSVG } from 'qrcode.react'
import { useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button, buttonVariants } from '@/components/ui/button'
import {
  applicationDraft,
  loanRequestSent,
  Notice,
  Receipt,
  rs,
  StepCard,
  approxRs,
} from '@/features/loans'
import { PERMISSIONS, requirePermission } from '@/features/permissions'

export const Route = createFileRoute('/_app/digital-lending/loans/pay')({
  // Running an application needs "Add" on Digital Lending
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.LENDING_CREATE),
  component: PayPage,
})

/** LOS sends rupees; our money helpers take paisa */
const rupees = (amount: number) => rs(Math.round(amount * 100))

/**
 * After LOS confirmed the customer's code: the down payment as a QR for the customer to scan.
 * Held in memory only, so a reload shows the "start again" message.
 */
function PayPage() {
  const navigate = useNavigate()
  const [sent] = useState(() => loanRequestSent.get())
  const [confirmed] = useState(() => loanRequestSent.confirmed())

  const startNew = () => {
    loanRequestSent.clear()
    applicationDraft.clear()
    void navigate({ to: '/digital-lending/loans/apply' })
  }

  if (!sent || !confirmed) {
    return (
      <Page title="Down payment" panel={false}>
        <StepCard narrow>
          <h2 className="text-xl font-semibold">Nothing to show here</h2>
          <p className="text-sm text-muted">
            This page shows the payment QR right after the customer&apos;s code is confirmed. It
            isn&apos;t kept after the page is reloaded.
          </p>
          <Link to="/digital-lending/loans/apply" className={buttonVariants()}>
            New loan application
          </Link>
        </StepCard>
      </Page>
    )
  }

  const differs = Math.abs(confirmed.amount - confirmed.plannedDownPayment) >= 0.01

  return (
    <Page title="Down payment" panel={false}>
      <StepCard
        narrow
        footer={
          <Button variant="ghost" onClick={startNew} className="ml-auto">
            Start a new application
          </Button>
        }
      >
        <h2 className="text-xl font-semibold">Scan to pay the down payment</h2>
        <p className="text-sm">
          Ask the customer to scan this QR with the {sent.bankName} app, from the account the loan
          is for.
        </p>
        <div className="rounded-lg border border-border bg-white p-4">
          <QRCodeSVG value={confirmed.qrString} size={220} marginSize={0} title="Down payment QR" />
        </div>
        <p className="rounded-md bg-brand-gradient px-4 py-2 text-2xl font-semibold text-white tabular-nums">
          {rupees(confirmed.amount)}
        </p>
        {differs && (
          <Notice tone="warning">
            The lending system asks for {rupees(confirmed.amount)}, but the plan&apos;s down payment
            was {rupees(confirmed.plannedDownPayment)}. The QR is for {rupees(confirmed.amount)};
            check with support if this looks wrong.
          </Notice>
        )}
        <Receipt
          rows={[
            { label: 'Loan eligibility no.', value: sent.referenceNumber },
            { label: 'Customer', value: sent.accountName },
            { label: 'Bank', value: sent.bankName },
            { label: 'Product', value: sent.productName },
            { label: 'Loan amount', value: rs(sent.loanPaisa) },
            { label: 'Plan', value: `${sent.tenure} × ${approxRs(sent.emiPaisa)}` },
          ]}
        />
        <Notice>
          Checking whether the customer has paid isn&apos;t connected yet. It comes next, with the
          payment status.
        </Notice>
      </StepCard>
    </Page>
  )
}
