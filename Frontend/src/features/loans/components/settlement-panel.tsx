import { Link, useNavigate } from '@tanstack/react-router'
import { ArrowLeft, CircleCheck, Clock, Download, FileText } from 'lucide-react'
import { useState } from 'react'
import { Button, buttonVariants } from '@/components/ui/button'
import { toast } from '@/components/ui/toast'
import { formatTransactionDate } from '@/features/transactions'
import { loansApi, useLoanAction } from '../api'
import { rs } from '../format'
import type { Application } from '../types'
import { DocumentField } from './document-field'
import { Notice } from './step-ui'

const BACK = '/digital-lending/settlements'

/**
 * The right side of Settlement Details: the settled loan's documents, the form that settles it
 * for users with "Add" on Digital Lending, or a note that it waits for settlement for everyone else
 * (the settle endpoint would refuse them).
 */
export function SettlementPanel({
  app,
  settlementPaisa,
  canSettle,
}: {
  app: Application
  settlementPaisa: number
  canSettle: boolean
}) {
  if (app.settlement) return <Settled app={app} />
  if (!canSettle) return <AwaitingSettlement />
  return <SettleForm app={app} settlementPaisa={settlementPaisa} />
}

function AwaitingSettlement() {
  return (
    <section className="flex flex-col items-center gap-3 rounded-lg border border-border bg-surface p-6 text-center">
      <span className="grid size-12 place-items-center rounded-full bg-warning-soft text-warning">
        <Clock aria-hidden className="size-6" />
      </span>
      <h2 className="text-lg font-semibold">Awaiting settlement</h2>
      <p className="text-sm text-muted">
        The loan is booked. A user who can settle loans uploads the signed delivery order invoice
        and the VAT bill.
      </p>
      <Link to={BACK} className={buttonVariants({ variant: 'outline' })}>
        <ArrowLeft aria-hidden />
        Back to settlements
      </Link>
    </section>
  )
}

/** Upload the signed Delivery Order Invoice and the VAT bill, then settle */
function SettleForm({ app, settlementPaisa }: { app: Application; settlementPaisa: number }) {
  const run = useLoanAction()
  const navigate = useNavigate()
  const [doi, setDoi] = useState<File | null>(null)
  const [bill, setBill] = useState<File | null>(null)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState<string | null>(null)

  const settle = async () => {
    if (saving) return
    if (!doi || !bill) {
      setError(!doi ? 'Upload the signed delivery order invoice.' : 'Upload the VAT bill.')
      return
    }
    setSaving(true)
    setError(null)
    try {
      await run(() => loansApi.settle(app.id, { doi, bill }))
      toast.success(`${app.booking?.deliveryInvoiceNo ?? app.reference} settled`)
      void navigate({ to: BACK })
    } catch (e) {
      setError(e instanceof Error ? e.message : 'The loan couldn’t be settled. Try again.')
      setSaving(false)
    }
  }

  return (
    <section className="flex flex-col gap-4 rounded-lg border border-border bg-surface p-5 lg:sticky lg:top-[72px]">
      <div>
        <h2 className="text-lg font-semibold">Documents</h2>
        <p className="mt-1 text-sm text-muted">
          Upload the signed delivery order invoice and the VAT bill for this sale, then settle.
        </p>
      </div>
      <DocumentField
        title="Delivery Order Invoice (Signed)"
        what="the signed delivery order invoice"
        file={doi}
        onChange={(f) => {
          setDoi(f)
          setError(null)
        }}
        disabled={saving}
      />
      <DocumentField
        title="VAT Bill"
        what="the VAT bill"
        file={bill}
        onChange={(f) => {
          setBill(f)
          setError(null)
        }}
        disabled={saving}
      />
      {error && <Notice tone="danger">{error}</Notice>}
      <div className="flex gap-2">
        <Link to={BACK} className={buttonVariants({ variant: 'outline', className: 'flex-[35]' })}>
          Cancel
        </Link>
        <Button className="flex-[65]" loading={saving} onClick={() => void settle()}>
          {saving ? 'Settling…' : `Settle ${rs(settlementPaisa)}`}
        </Button>
      </div>
    </section>
  )
}

function Settled({ app }: { app: Application }) {
  const s = app.settlement
  if (!s) return null
  return (
    <section className="flex flex-col items-center gap-3 rounded-lg border border-border bg-surface p-6 text-center">
      <span className="grid size-12 place-items-center rounded-full bg-success text-white">
        <CircleCheck aria-hidden className="size-6" />
      </span>
      <h2 className="text-lg font-semibold">Settled</h2>
      <p className="text-sm text-muted">
        Settled {formatTransactionDate(s.settledAt)}
        {s.settledBy && ` by ${s.settledBy}`}
      </p>
      <DocumentLink app={app} kind="doi" title="Delivery Order Invoice" fileName={s.doiFileName} />
      <DocumentLink app={app} kind="vat-bill" title="VAT Bill" fileName={s.billFileName} />
      <Link to={BACK} className={buttonVariants({ variant: 'outline' })}>
        <ArrowLeft aria-hidden />
        Back to settlements
      </Link>
    </section>
  )
}

/** Downloads a settled loan's document; it needs sign-in, so it can't be a plain link */
function DocumentLink({
  app,
  kind,
  title,
  fileName,
}: {
  app: Application
  kind: 'doi' | 'vat-bill'
  title: string
  fileName: string
}) {
  const [busy, setBusy] = useState(false)
  const open = async () => {
    setBusy(true)
    try {
      await loansApi.downloadDocument(app.id, kind, fileName)
    } catch (e) {
      toast.error(
        e instanceof Error ? e.message : 'The document couldn’t be downloaded. Try again.',
      )
    } finally {
      setBusy(false)
    }
  }
  return (
    <button
      type="button"
      onClick={() => void open()}
      disabled={busy}
      title={`Download ${fileName}`}
      className="flex w-full max-w-sm cursor-pointer items-center gap-2 rounded-md border border-border px-3 py-2 text-left text-sm hover:bg-accent disabled:cursor-wait disabled:opacity-70"
    >
      <FileText aria-hidden className="size-4 shrink-0 text-primary" />
      <span className="min-w-0 flex-1">
        <span className="block font-medium">{title}</span>
        <span className="block truncate text-muted">{fileName}</span>
      </span>
      <Download aria-hidden className="size-4 shrink-0 text-muted" />
    </button>
  )
}
