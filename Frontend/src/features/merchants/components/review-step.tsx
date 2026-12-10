import { CircleAlert, CircleCheck, Download, SquarePen } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { toast } from '@/components/ui/toast'
import { Button } from '@/components/ui/button'
import { FormActions } from '@/components/ui/form-actions'
import { downloadDocument } from '../api'
import {
  BUSINESS_NATURES,
  BUSINESS_TYPES,
  CONTACT_ROLES,
  documentPath,
  labelOf,
  ONBOARDING_STEPS,
  outletChoices,
  type DocumentValue,
  type MerchantOnboarding,
  type OnboardingStepKey,
} from '../onboarding'

interface ReviewStepProps {
  onboarding: MerchantOnboarding
  /** Opens a step to change it (until the merchant is approved) */
  onEdit?: (step: OnboardingStepKey) => void
  onBack: () => void
  /** Sends a finished draft for approval */
  onSubmit: () => void
  submitting: boolean
  /** Makes a submitted merchant active; omit when the user can't approve */
  onApprove?: () => void
  approving: boolean
}

/** Onboarding step 7: everything on one page, then submit (and later, approve) */
export function ReviewStep({
  onboarding: o,
  onEdit,
  onBack,
  onSubmit,
  submitting,
  onApprove,
  approving,
}: ReviewStepProps) {
  const dataSteps = ONBOARDING_STEPS.filter((s) => s.key !== 'review')
  const missing = dataSteps.filter((s) => !o.completedSteps.includes(s.key))
  const outletName = new Map(outletChoices(o).map((x) => [x.id, x.label]))

  return (
    <div className="flex flex-col gap-6">
      <Status onboarding={o} missing={missing.map((s) => s.label)} />

      <ReviewSection title="Company" step="company" onEdit={onEdit}>
        <Row label="Company name">{o.company.name}</Row>
        <Row label="Merchant code">{o.company.merchantCode}</Row>
        <Row label="PAN/VAT number">{o.company.panNumber}</Row>
        <Row label="Registration number">{o.company.registrationNumber || '–'}</Row>
        <Row label="Registration date">{o.company.registrationDate ?? '–'}</Row>
        <Row label="Phone and email">
          {o.company.phoneNumber}, {o.company.email}
        </Row>
      </ReviewSection>

      <ReviewSection title="Shareholders" step="shareholders" onEdit={onEdit}>
        {o.shareholders.shareholders.length === 0 && <Row label="Shareholders">–</Row>}
        {o.shareholders.shareholders.map((s, i) => (
          <Row key={i} label={`${s.sharePercent}%`}>
            {s.name}
            <span className="block text-xs text-muted">
              {s.phoneNumber}, {s.email}
            </span>
          </Row>
        ))}
        <Row label="Registration certificate">
          <Document
            merchantId={o.id}
            value={o.shareholders.registrationCertificate}
            path={documentPath.registration}
          />
        </Row>
        <Row label="PAN/VAT certificate">
          <Document
            merchantId={o.id}
            value={o.shareholders.panVatCertificate}
            path={documentPath.panVat}
          />
        </Row>
      </ReviewSection>

      <ReviewSection title="Contacts" step="contacts" onEdit={onEdit}>
        {CONTACT_ROLES.map(({ key, label }) => {
          const c = o.contacts[key]
          return (
            <Row key={key} label={label}>
              {c ? (
                <>
                  {c.name}
                  <span className="block text-xs text-muted">
                    {c.phoneNumber}, {c.email}
                  </span>
                </>
              ) : (
                '–'
              )}
            </Row>
          )
        })}
      </ReviewSection>

      <ReviewSection title="Branches and outlets" step="outlets" onEdit={onEdit}>
        {o.branches.length === 0 && <Row label="Branches">–</Row>}
        {o.branches.map((b) => (
          <Row key={b.id} label={b.name}>
            <span className="block text-xs text-muted">{b.contactNumber}</span>
            {b.outlets.length === 0 ? (
              <span className="block text-muted">No outlets</span>
            ) : (
              <ul className="mt-1 flex flex-col gap-1">
                {b.outlets.map((x) => (
                  <li key={x.id}>
                    {x.name}, {x.contactNumber}
                    <span className="block text-xs text-muted">
                      {x.terminals.length ? `Terminals: ${x.terminals.join(', ')}` : 'No terminals'}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </Row>
        ))}
      </ReviewSection>

      <ReviewSection title="Business" step="business" onEdit={onEdit}>
        <Row label="Type of business">
          {o.business ? labelOf(BUSINESS_TYPES, o.business.businessType) : '–'}
        </Row>
        <Row label="Nature of business">
          {o.business ? labelOf(BUSINESS_NATURES, o.business.businessNature) : '–'}
        </Row>
      </ReviewSection>

      <ReviewSection title="Settlement accounts" step="settlement" onEdit={onEdit}>
        {o.settlement.company ? (
          <AccountRow merchantId={o.id} label="Company account" account={o.settlement.company} />
        ) : (
          <Row label="Company account">–</Row>
        )}
        {o.settlement.outletAccounts.map((a) => (
          <AccountRow
            merchantId={o.id}
            key={a.outletId}
            label={outletName.get(a.outletId ?? '') ?? 'Outlet account'}
            account={a}
          />
        ))}
      </ReviewSection>

      <FormActions>
        <Button variant="outline" onClick={onBack}>
          Back
        </Button>
        {o.status === 'draft' && (
          <Button onClick={onSubmit} loading={submitting} disabled={missing.length > 0}>
            Submit for approval
          </Button>
        )}
        {o.status === 'submitted' && onApprove && (
          <Button onClick={onApprove} loading={approving}>
            Approve merchant
          </Button>
        )}
      </FormActions>
    </div>
  )
}

function Status({ onboarding, missing }: { onboarding: MerchantOnboarding; missing: string[] }) {
  if (onboarding.status === 'active') {
    return (
      <Notice tone="done">
        This merchant is approved. Use Edit on any section to change its details; it stays approved.
      </Notice>
    )
  }
  if (onboarding.status === 'submitted') {
    return (
      <Notice tone="done">
        Submitted for approval. Once approved, the merchant becomes active and can have users.
      </Notice>
    )
  }
  return missing.length > 0 ? (
    <Notice tone="todo">Finish these steps before submitting: {missing.join(', ')}.</Notice>
  ) : (
    <Notice tone="done">
      Every step is complete. Check the details, then submit for approval.
    </Notice>
  )
}

function Notice({ tone, children }: { tone: 'done' | 'todo'; children: ReactNode }) {
  const Icon = tone === 'done' ? CircleCheck : CircleAlert
  return (
    <p
      className={
        tone === 'done'
          ? 'flex items-start gap-2 rounded-md bg-success-soft px-4 py-3 text-sm text-success'
          : 'flex items-start gap-2 rounded-md bg-warning-soft px-4 py-3 text-sm text-warning'
      }
    >
      <Icon className="mt-0.5 size-4 shrink-0" aria-hidden />
      <span>{children}</span>
    </p>
  )
}

function ReviewSection({
  title,
  step,
  onEdit,
  children,
}: {
  title: string
  step: OnboardingStepKey
  onEdit?: (step: OnboardingStepKey) => void
  children: ReactNode
}) {
  return (
    <section className="rounded-md border border-border">
      <div className="flex items-center justify-between gap-3 border-b border-rule px-4 py-2.5">
        <h3 className="text-sm font-semibold">{title}</h3>
        {onEdit && (
          <Button
            variant="ghost"
            size="sm"
            onClick={() => onEdit(step)}
            aria-label={`Edit ${title}`}
          >
            <SquarePen /> Edit
          </Button>
        )}
      </div>
      <dl className="divide-y divide-rule px-4">{children}</dl>
    </section>
  )
}

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="grid gap-1 py-2.5 text-sm sm:grid-cols-[13rem_1fr] sm:gap-3">
      <dt className="text-muted">{label}</dt>
      <dd className="min-w-0 break-words">{children}</dd>
    </div>
  )
}

/** A saved file: its name and a download link, or a note that it must be uploaded again */
function Document({
  merchantId,
  value,
  path,
}: {
  merchantId: string
  value: DocumentValue | null
  path: string
}) {
  const [downloading, setDownloading] = useState(false)
  if (!value) return '–'
  if (!value.stored) {
    return (
      <>
        {value.fileName}
        <span className="block text-xs font-medium text-danger">
          The file wasn’t kept. Upload it again.
        </span>
      </>
    )
  }
  const download = async () => {
    setDownloading(true)
    try {
      await downloadDocument(merchantId, path, value.fileName)
    } catch {
      toast.error(`Couldn't download ${value.fileName}. Try again.`)
    } finally {
      setDownloading(false)
    }
  }
  return (
    <span className="inline-flex flex-wrap items-center gap-x-2">
      <span className="break-all">{value.fileName}</span>
      <Button
        variant="ghost"
        size="sm"
        className="-my-1 h-7 px-2"
        loading={downloading}
        onClick={() => void download()}
        aria-label={`Download ${value.fileName}`}
      >
        <Download /> Download
      </Button>
    </span>
  )
}

function AccountRow({
  merchantId,
  label,
  account,
}: {
  merchantId: string
  label: string
  account: NonNullable<MerchantOnboarding['settlement']['company']>
}) {
  return (
    <Row label={label}>
      {account.bankName}, {account.bankBranch}
      <span className="block text-xs text-muted">
        {account.accountName}, {account.accountNumber}
      </span>
      <span className="mt-0.5 block text-xs text-muted">
        Cheque:{' '}
        <Document
          merchantId={merchantId}
          value={account.cheque}
          path={documentPath.cheque(account.outletId)}
        />
      </span>
    </Row>
  )
}
