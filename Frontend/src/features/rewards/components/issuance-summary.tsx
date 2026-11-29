import { Check, CircleAlert, Copy, TriangleAlert } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { Dialog } from '@/components/ui/dialog'
import { copyText } from '@/lib/copy-text'
import { formatDateTime } from '@/lib/utils'
import { formatRupees } from '../attempt'
import type { RewardIssuance } from '../schemas'
import { RewardStatusBadge } from './reward-status-badge'

/** One issuance laid out as a slip: the result, the voucher, and the references to quote. */
export function IssuanceSummary({
  issuance: r,
  showBank = false,
}: {
  issuance: RewardIssuance
  showBank?: boolean
}) {
  return (
    <div className="flex flex-col gap-6">
      <div className="flex items-end justify-between gap-4 border-b-2 border-foreground/80 pb-4">
        <div className="min-w-0">
          <p className="text-sm text-muted">{r.productName}</p>
          <p className="text-2xl font-semibold">
            {r.amount !== null ? formatRupees(r.amount) : r.productCode}
          </p>
        </div>
        <RewardStatusBadge status={r.status} />
      </div>

      <Outcome issuance={r} />

      {r.voucherCode && <VoucherCode code={r.voucherCode} expiresAt={r.voucherExpiresAt} />}

      <Section title="Customer">
        {r.mobileNumber && <Row label="Mobile number">{r.mobileNumber}</Row>}
        <Row label="Your reference">
          {r.customerReference ?? <span className="text-muted">—</span>}
        </Row>
      </Section>

      <Section title="References">
        <Row label="Issuance ID">
          <span className="font-mono text-xs select-all">{r.id}</span>
        </Row>
        {r.engineRequestId && (
          <Row label="Engine request">
            <span className="font-mono text-xs select-all">{r.engineRequestId}</span>
          </Row>
        )}
        {r.engineTransactionId && (
          <Row label="Engine transaction">
            <span className="font-mono text-xs select-all">{r.engineTransactionId}</span>
          </Row>
        )}
        <Row label="Product code">{r.productCode}</Row>
        {showBank && <Row label="Bank">{r.bankName}</Row>}
        <Row label="Issued by">{r.issuedBy}</Row>
        <Row label="Requested">{formatDateTime(r.createdAt)}</Row>
        {r.completedAt && <Row label="Completed">{formatDateTime(r.completedAt)}</Row>}
      </Section>
    </div>
  )
}

/** What happened, in words, when it wasn't a plain success */
function Outcome({ issuance: r }: { issuance: RewardIssuance }) {
  if (r.status === 'unknown') {
    return (
      <Notice tone="warning" icon={<TriangleAlert />} title="Check before issuing again">
        {r.failureReason} Quote the issuance ID below to Fintara support.
      </Notice>
    )
  }
  if (r.status === 'failed') {
    return (
      <Notice tone="danger" icon={<CircleAlert />} title="Not issued">
        {r.failureReason ?? 'The redemption engine refused this reward.'}
      </Notice>
    )
  }
  if (r.status === 'pending') {
    return (
      <Notice tone="warning" icon={<TriangleAlert />} title="Still processing">
        The redemption engine hasn&apos;t answered yet. This page updates by itself; don&apos;t
        issue the reward again.
      </Notice>
    )
  }
  return r.warning ? (
    <Notice tone="warning" icon={<TriangleAlert />} title="Issued, with a note">
      {r.warning}
    </Notice>
  ) : null
}

function VoucherCode({ code, expiresAt }: { code: string; expiresAt: string | null }) {
  const [copied, setCopied] = useState(false)
  return (
    <div className="rounded-md border border-border p-4">
      <p className="text-sm text-muted">Voucher code for the customer</p>
      <div className="mt-1 flex flex-wrap items-center justify-between gap-3">
        <p className="font-mono text-lg font-semibold tracking-wider select-all">{code}</p>
        <Button
          variant="outline"
          onClick={() => void copyText(code).then((ok) => ok && setCopied(true))}
        >
          {copied ? <Check /> : <Copy />}
          {copied ? 'Copied' : 'Copy code'}
        </Button>
      </div>
      {expiresAt && (
        <p className="mt-2 text-xs text-muted">Valid until {formatDateTime(expiresAt)}</p>
      )}
    </div>
  )
}

function Notice({
  tone,
  icon,
  title,
  children,
}: {
  tone: 'warning' | 'danger'
  icon: ReactNode
  title: string
  children: ReactNode
}) {
  return (
    <div
      role="status"
      className={
        tone === 'danger'
          ? 'flex gap-3 rounded-md bg-danger-soft p-4 text-sm text-danger [&_svg]:size-5 [&_svg]:shrink-0'
          : 'flex gap-3 rounded-md bg-warning-soft p-4 text-sm text-warning [&_svg]:size-5 [&_svg]:shrink-0'
      }
    >
      {icon}
      <div>
        <p className="font-semibold">{title}</p>
        <p className="mt-0.5">{children}</p>
      </div>
    </div>
  )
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

/** The summary in a side panel, so the history list stays where it was. Null closes it. */
export function IssuanceDetails({
  issuance,
  onClose,
  showBank = false,
}: {
  issuance: RewardIssuance | null
  onClose: () => void
  showBank?: boolean
}) {
  return (
    <Dialog
      variant="sheet"
      open={issuance !== null}
      onClose={onClose}
      title="Reward details"
      description={issuance ? formatDateTime(issuance.createdAt) : undefined}
    >
      {issuance && <IssuanceSummary issuance={issuance} showBank={showBank} />}
    </Dialog>
  )
}
