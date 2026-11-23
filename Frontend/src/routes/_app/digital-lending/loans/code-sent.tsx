import { createFileRoute, Link, useNavigate } from '@tanstack/react-router'
import { MessageSquareText } from 'lucide-react'
import { useState } from 'react'
import { ApiError } from '@/lib/api-client'
import { formErrorsFrom } from '@/lib/form-errors'
import { Page } from '@/components/layout/page'
import { Button, buttonVariants } from '@/components/ui/button'
import {
  applicationDraft,
  CodeInput,
  confirmLoan,
  loanRequestSent,
  Notice,
  Receipt,
  rs,
  StepCard,
  StepIcon,
} from '@/features/loans'
import { PERMISSIONS, requirePermission } from '@/features/permissions'

export const Route = createFileRoute('/_app/digital-lending/loans/code-sent')({
  // Running an application needs "Add" on Digital Lending
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.LENDING_CREATE),
  component: CodeSentPage,
})

/**
 * After LOS accepted a loan request and texted the customer a code. The details come from memory
 * (never the address bar or storage), so a reload shows the "start again" message.
 */
function CodeSentPage() {
  const navigate = useNavigate()
  const [sent] = useState(() => loanRequestSent.get())
  const [digits, setDigits] = useState<string[]>(() => Array.from({ length: 6 }, () => ''))
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const code = digits.join('')
  const complete = /^\d{6}$/.test(code)

  const confirm = async () => {
    if (!sent || !complete || busy) return
    setBusy(true)
    setError(null)
    try {
      const result = await confirmLoan(sent.referenceNumber, code)
      loanRequestSent.confirm({
        amount: result.amount,
        qrString: result.qrString,
        plannedDownPayment: result.plannedDownPayment,
      })
      void navigate({ to: '/digital-lending/loans/pay' })
    } catch (err) {
      const { fields, root } = formErrorsFrom(err)
      const wait =
        err instanceof ApiError && err.status === 429
          ? (err.body as { retryAfterSeconds?: unknown } | undefined)?.retryAfterSeconds
          : null
      setError(
        [fields.code ?? root, typeof wait === 'number' ? `Try again in ${wait} seconds.` : null]
          .filter(Boolean)
          .join(' ') || 'The code could not be checked. Try again.',
      )
      // A wrong code is typed again; after no answer, the same code is tried again
      if (!(err instanceof ApiError) || err.status !== 502) {
        setDigits(Array.from({ length: 6 }, () => ''))
      }
      setBusy(false)
    }
  }

  const editDetails = () => {
    applicationDraft.restore()
    void navigate({ to: '/digital-lending/loans/apply' })
  }
  const startNew = () => {
    loanRequestSent.clear()
    applicationDraft.clear()
    void navigate({ to: '/digital-lending/loans/apply' })
  }

  return (
    <Page title="Verify customer" panel={false}>
      {sent ? (
        <StepCard
          narrow
          footer={
            <>
              <Button variant="outline" onClick={editDetails}>
                Edit details
              </Button>
              <Button variant="ghost" onClick={startNew} className="ml-auto">
                Start a new application
              </Button>
            </>
          }
        >
          <StepIcon>
            <MessageSquareText />
          </StepIcon>
          <h2 className="text-xl font-semibold">Enter the customer&apos;s code</h2>
          <p className="text-sm">
            {sent.bankName} texted a 6-digit code to the mobile ending in{' '}
            <span className="font-semibold tabular-nums">{sent.mobileEnd}</span>. Ask the customer
            to read it out.
          </p>
          <CodeInput
            digits={digits}
            onChange={(next) => {
              setDigits(next)
              setError(null)
            }}
            onEnter={() => void confirm()}
            disabled={busy}
          />
          {error && <Notice tone="danger">{error}</Notice>}
          <Button onClick={() => void confirm()} disabled={!complete} loading={busy}>
            Confirm code
          </Button>
          <Receipt
            rows={[
              { label: 'Reference no.', value: sent.referenceNumber },
              { label: 'Customer', value: sent.accountName },
              { label: 'Bank', value: sent.bankName },
              { label: 'Product', value: sent.productName },
              { label: 'Down payment', value: rs(sent.downPaymentPaisa) },
              { label: 'Loan amount', value: rs(sent.loanPaisa) },
              { label: 'Plan', value: `${sent.tenure} × ${rs(sent.emiPaisa)}` },
            ]}
          />
        </StepCard>
      ) : (
        <StepCard narrow>
          <h2 className="text-xl font-semibold">Nothing to show here</h2>
          <p className="text-sm text-muted">
            This page shows a loan request right after it&apos;s sent. The details aren&apos;t kept
            after the page is reloaded.
          </p>
          <Link to="/digital-lending/loans/apply" className={buttonVariants()}>
            New loan application
          </Link>
        </StepCard>
      )}
    </Page>
  )
}
