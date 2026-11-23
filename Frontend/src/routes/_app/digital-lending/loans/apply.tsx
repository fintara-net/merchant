import { useQuery } from '@tanstack/react-query'
import { createFileRoute, useNavigate } from '@tanstack/react-router'
import {
  CalendarDays,
  Check,
  CircleAlert,
  CircleCheck,
  ShieldCheck,
  Smartphone,
} from 'lucide-react'
import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { Input, Label } from '@/components/ui/input'
import { Select } from '@/components/ui/select'
import { Skeleton } from '@/components/ui/skeleton'
import { EmptyState, Table, TBody, Td, TFoot, Th, THead } from '@/components/ui/table'
import {
  applicationDraft,
  catalogQueryOptions,
  FIELD_NAMES,
  lendingBanksQueryOptions,
  LOANS_USE_REAL_LOS,
  loansApi,
  LosError,
  bankMismatch,
  useLoanAction,
  loanRequestSent,
  newRequestKey,
  requestLoan,
  pct,
  quoteQueryOptions,
  rs,
  NumberedHeading,
  validateCustomer,
  type ApplyEntry,
  type Catalog,
  type CustomerFields,
} from '@/features/loans'
import { ApiError } from '@/lib/api-client'
import { formErrorsFrom } from '@/lib/form-errors'
import { cn } from '@/lib/utils'
import { PERMISSIONS, requirePermission } from '@/features/permissions'

export const Route = createFileRoute('/_app/digital-lending/loans/apply')({
  // Running an application needs "Add" on Digital Lending
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.LENDING_CREATE),
  component: ApplyPage,
})

const DEFAULT_TENURE = 6
const EMPTY: CustomerFields = { bankId: '', accountNumber: '', accountName: '', mobile: '' }
/** Made-up customer for the demo flow only (it never reaches LOS); doesn't end in 0, so approved */
const SAMPLE = {
  accountNumber: '00115161234',
  accountName: 'Ram Bahadur Thapa',
  mobile: '9841234521',
}

/** The first screen of a sale: product, plan and the customer's bank details */
function ApplyPage() {
  const { data: catalog, isPending, isError, refetch } = useQuery(catalogQueryOptions)
  // "Edit details" or "Try another bank" may have sent us here; a later visit starts empty
  const [entry] = useState<ApplyEntry | null>(() => applicationDraft.peek())
  useEffect(() => applicationDraft.consumed(), [])

  return (
    <Page title="New loan application" panel={false}>
      {isError ? (
        <section className="rounded-lg border border-border bg-surface">
          <EmptyState
            icon={<CircleAlert />}
            title="Couldn't load the products"
            description="Check your connection, then try again."
            action={
              <Button variant="outline" onClick={() => void refetch()}>
                Try again
              </Button>
            }
          />
        </section>
      ) : isPending ? (
        <div className="grid gap-4 lg:grid-cols-[minmax(0,1fr)_20rem]">
          <Skeleton className="h-[36rem] w-full" />
          <Skeleton className="h-72 w-full" />
        </div>
      ) : catalog.products.length === 0 ? (
        <section className="rounded-lg border border-border bg-surface">
          <EmptyState
            icon={<Smartphone />}
            title="No products are set up for EMI"
            description="Products appear here once they're added to the lending catalogue."
          />
        </section>
      ) : (
        <ApplyForm catalog={catalog} entry={entry} />
      )}
    </Page>
  )
}

function ApplyForm({ catalog, entry }: { catalog: Catalog; entry: ApplyEntry | null }) {
  const navigate = useNavigate()
  // The key for the current attempt at a loan request, and the details it was made for
  const attempt = useRef<{ fingerprint: string; key: string } | null>(null)
  const run = useLoanAction()

  const start = entry?.kind === 'restore' ? entry.draft : entry
  const startProduct = catalog.products.some((p) => p.id === start?.productId)
    ? start?.productId
    : catalog.products[0]?.id

  const [category, setCategory] = useState('')
  const [brand, setBrand] = useState('')
  const [productId, setProductId] = useState(startProduct ?? '')
  const [tenure, setTenure] = useState(start?.tenure ?? DEFAULT_TENURE)
  const [fields, setFields] = useState<CustomerFields>(() =>
    entry?.kind === 'restore'
      ? {
          bankId: entry.draft.bankId,
          accountNumber: entry.draft.accountNumber,
          accountName: entry.draft.accountName,
          mobile: entry.draft.mobile,
        }
      : entry?.kind === 'retry'
        ? { ...EMPTY, accountName: entry.accountName }
        : EMPTY,
  )
  const excludeBankId = entry?.kind === 'retry' ? entry.excludeBankId : null
  const [touched, setTouched] = useState<Partial<Record<keyof CustomerFields, boolean>>>({})
  const [serverErrors, setServerErrors] = useState<Record<string, string>>({})
  const [showSchedule, setShowSchedule] = useState(false)
  const [submitting, setSubmitting] = useState(false)
  const [submitError, setSubmitError] = useState<string | null>(null)

  const products = useMemo(
    () =>
      catalog.products.filter(
        (p) => (!category || p.categorySlug === category) && (!brand || p.brand === brand),
      ),
    [catalog, category, brand],
  )
  const product = products.find((p) => p.id === productId) ?? products[0]
  const plan =
    product?.plans.find((p) => p.tenure === tenure) ??
    product?.plans.find((p) => p.tenure === DEFAULT_TENURE) ??
    product?.plans[0]
  const banksQuery = useQuery(lendingBanksQueryOptions)
  const liveBanks = banksQuery.data ?? []
  const bank = liveBanks.find((b) => b.id === fields.bankId)
  // Demo banks carry lending rules (tenures, loan limits); real LOS banks don't yet
  const unfitFor = (id: string) => {
    const rules = catalog.banks.find((b) => b.id === id)
    return rules && plan ? bankMismatch(rules, plan) : null
  }
  const bankProblem = bank ? unfitFor(bank.id) : null

  const { data: quote } = useQuery({
    ...quoteQueryOptions(product?.id ?? '', plan?.tenure ?? 0),
    enabled: Boolean(product && plan),
  })
  const schedule =
    quote && product && plan && quote.productId === product.id && quote.plan.tenure === plan.tenure
      ? quote.schedule
      : null

  const errors = validateCustomer(fields)
  const missing = (Object.keys(errors) as (keyof CustomerFields)[]).map((k) => FIELD_NAMES[k])
  const errorFor = (k: keyof CustomerFields) =>
    (touched[k] ? errors[k] : undefined) ?? serverErrors[k]

  const setField = (k: keyof CustomerFields, value: string) => {
    const clean = k === 'accountNumber' || k === 'mobile' ? value.replace(/\D/g, '') : value
    setFields((f) => ({ ...f, [k]: clean }))
    setServerErrors((e) => {
      const next = { ...e }
      delete next[k]
      return next
    })
  }
  const touch = (k: keyof CustomerFields) => setTouched((t) => ({ ...t, [k]: true }))

  const fillSample = () => {
    const sampleBank = liveBanks.find((b) => b.id !== excludeBankId && !unfitFor(b.id))
    setFields({ ...SAMPLE, bankId: fields.bankId || sampleBank?.id || '' })
    setServerErrors({})
  }

  const submit = async () => {
    setTouched({ bankId: true, accountNumber: true, accountName: true, mobile: true })
    if (!product || !plan || missing.length || bankProblem) return
    const input = {
      productId: product.id,
      tenure: plan.tenure,
      bankId: fields.bankId,
      bank,
      accountNumber: fields.accountNumber,
      accountName: fields.accountName.trim(),
      mobile: fields.mobile,
    }
    if (!bank) return

    if (!LOANS_USE_REAL_LOS) {
      // Demo: the whole journey runs on the sample LOS, from the code to the receipt
      setSubmitting(true)
      setSubmitError(null)
      try {
        applicationDraft.save(input)
        const app = await run(() => loansApi.createApplication(input))
        void navigate({
          to: '/digital-lending/loans/applications/$applicationId',
          params: { applicationId: app.id },
        })
      } catch (err) {
        if (err instanceof LosError) setServerErrors(err.fields)
        setSubmitError(
          err instanceof Error ? err.message : 'Something went wrong. Please try again.',
        )
        setSubmitting(false)
      }
      return
    }

    // Real LOS: LOS takes rupees; our plans are in paisa and already add up (down payment + loan = MRP)
    const details = {
      bankId: bank.id,
      accountNumber: input.accountNumber,
      accountName: input.accountName,
      mobile: input.mobile,
      productName: product.name,
      tenure: plan.tenure,
      mrp: product.mrpPaisa / 100,
      downPayment: plan.downPaymentPaisa / 100,
      loanAmount: plan.loanPaisa / 100,
    }
    // One key per attempt: clicking again with the same details can't send a second SMS
    const fingerprint = JSON.stringify(details)
    if (attempt.current?.fingerprint !== fingerprint) {
      attempt.current = { fingerprint, key: newRequestKey() }
    }

    setSubmitting(true)
    setSubmitError(null)
    try {
      applicationDraft.save(input)
      const { referenceNumber } = await requestLoan({ ...details, requestKey: attempt.current.key })
      loanRequestSent.set({
        referenceNumber,
        mobileEnd: input.mobile.slice(-4),
        accountName: input.accountName,
        bankName: bank.name,
        productName: product.name,
        tenure: plan.tenure,
        downPaymentPaisa: plan.downPaymentPaisa,
        loanPaisa: plan.loanPaisa,
        emiPaisa: plan.emiPaisa,
      })
      void navigate({ to: '/digital-lending/loans/code-sent' })
    } catch (err) {
      const { fields: fieldErrors, root } = formErrorsFrom(err)
      const onForm = Object.fromEntries(
        Object.entries(fieldErrors).filter(([k]) => k in EMPTY),
      ) as Record<string, string>
      setServerErrors(onForm)
      const others = Object.entries(fieldErrors)
        .filter(([k]) => !(k in EMPTY))
        .map(([, m]) => m)
      const wait = retryAfterSeconds(err)
      setSubmitError(
        [root, ...others, wait ? `Try again in ${wait} seconds.` : null]
          .filter(Boolean)
          .join(' ') || (Object.keys(onForm).length ? 'Check the highlighted details.' : null),
      )
      setSubmitting(false)
    }
  }

  return (
    <>
      {excludeBankId && (
        <p className="rounded-md border-l-4 border-primary bg-surface px-4 py-3 text-sm">
          The last bank didn&apos;t approve this application. Choose another bank and enter the
          customer&apos;s account at that bank.
        </p>
      )}
      <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1fr)_20rem]">
        <div className="flex min-w-0 flex-col gap-4">
          {/* 1. Product */}
          <section className="rounded-lg border border-border bg-surface p-5 sm:p-6">
            <NumberedHeading n={1}>Choose a product</NumberedHeading>
            <div className="grid gap-4 sm:grid-cols-2">
              <FormField id="loan-category" label="Category">
                <Select
                  id="loan-category"
                  value={category}
                  onChange={(e) => setCategory(e.target.value)}
                >
                  <option value="">All categories</option>
                  {catalog.categories.map((c) => (
                    <option key={c.slug} value={c.slug}>
                      {c.name}
                    </option>
                  ))}
                </Select>
              </FormField>
              <FormField id="loan-brand" label="Brand">
                <Select id="loan-brand" value={brand} onChange={(e) => setBrand(e.target.value)}>
                  <option value="">All brands</option>
                  {catalog.brands.map((b) => (
                    <option key={b} value={b}>
                      {b}
                    </option>
                  ))}
                </Select>
              </FormField>
            </div>
            <div className="mt-4">
              <FormField
                id="loan-product"
                label="Product"
                error={products.length ? undefined : 'No products match these filters.'}
              >
                <Select
                  id="loan-product"
                  value={product?.id ?? ''}
                  onChange={(e) => setProductId(e.target.value)}
                >
                  {products.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name}: {rs(p.mrpPaisa)}
                    </option>
                  ))}
                </Select>
              </FormField>
            </div>

            {product && plan && (
              <>
                <div className="mt-4 flex items-center gap-4 rounded-md bg-surface-sunken p-4">
                  <span className="grid size-11 shrink-0 place-items-center rounded-md bg-brand-gradient text-white">
                    <Smartphone className="size-5" aria-hidden />
                  </span>
                  <div className="min-w-0 flex-1">
                    <p className="truncate font-semibold">{product.name}</p>
                    <p className="text-sm text-muted">
                      {pct(product.financeBps)} financed by the bank,{' '}
                      {pct(10_000 - product.financeBps)} down payment ({rs(plan.downPaymentPaisa)})
                    </p>
                  </div>
                  <div className="text-right">
                    <p className="text-xs text-muted">MRP</p>
                    <p className="font-semibold tabular-nums">{rs(product.mrpPaisa)}</p>
                  </div>
                </div>

                <p className="mt-5 mb-2 text-sm font-medium">Installment plan</p>
                <div
                  className="grid grid-cols-2 gap-3 sm:grid-cols-4"
                  role="radiogroup"
                  aria-label="Installment plan"
                >
                  {product.plans.map((p) => {
                    const on = p.tenure === plan.tenure
                    return (
                      <button
                        type="button"
                        key={p.tenure}
                        role="radio"
                        aria-checked={on}
                        onClick={() => setTenure(p.tenure)}
                        className={cn(
                          'relative flex flex-col items-start gap-0.5 rounded-md border p-3 text-left transition-colors',
                          on
                            ? 'border-primary bg-surface ring-1 ring-primary'
                            : 'border-border hover:border-primary/60',
                        )}
                      >
                        {on && (
                          <CircleCheck
                            aria-hidden
                            className="absolute top-2 right-2 size-4 text-primary"
                          />
                        )}
                        <span className="text-xl font-semibold">
                          {p.tenure}
                          <span className="ml-1 text-xs font-normal text-muted">months</span>
                        </span>
                        <span className="text-sm tabular-nums">
                          {rs(p.emiPaisa)}
                          <span className="text-xs text-muted"> / month</span>
                        </span>
                        <span className="mt-1 rounded-sm bg-success-soft px-1.5 py-0.5 text-[11px] font-semibold text-success">
                          0% interest
                        </span>
                      </button>
                    )
                  })}
                </div>
                <p className="mt-3 text-sm text-muted">
                  Total payable{' '}
                  <span className="font-semibold text-foreground">{rs(product.mrpPaisa)}</span> =
                  down payment {rs(plan.downPaymentPaisa)} + {plan.tenure} installments. No interest
                  and no hidden charges.
                </p>
              </>
            )}
          </section>

          {/* 2. Customer */}
          <section className="rounded-lg border border-border bg-surface p-5 sm:p-6">
            <div className="flex items-start justify-between gap-3">
              <NumberedHeading n={2}>Customer bank details</NumberedHeading>
              {/* Demo only: with the real LOS the request texts a real mobile, so staff type it */}
              {!LOANS_USE_REAL_LOS && (
                <Button variant="ghost" size="sm" onClick={fillSample}>
                  Fill sample customer
                </Button>
              )}
            </div>

            <FormField
              id="loan-bank"
              label="Bank"
              error={
                banksQuery.isError
                  ? banksQuery.error.message
                  : (errorFor('bankId') ?? bankProblem ?? undefined)
              }
            >
              <Select
                id="loan-bank"
                value={fields.bankId}
                disabled={banksQuery.isPending || banksQuery.isError}
                onChange={(e) => {
                  setField('bankId', e.target.value)
                  touch('bankId')
                }}
              >
                <option value="">
                  {banksQuery.isPending
                    ? 'Loading banks…'
                    : liveBanks.length === 0
                      ? 'No banks are available right now'
                      : 'Choose the customer’s bank'}
                </option>
                {liveBanks.map((b) => {
                  const excluded = b.id === excludeBankId
                  const unfit = unfitFor(b.id)
                  return (
                    <option
                      key={b.id}
                      value={b.id}
                      disabled={excluded || (unfit !== null && b.id !== fields.bankId)}
                    >
                      {b.name}
                      {excluded ? ' (didn’t approve)' : unfit ? ' (plan not offered)' : ''}
                    </option>
                  )
                })}
              </Select>
            </FormField>
            {banksQuery.isError && (
              <Button
                variant="outline"
                size="sm"
                className="mt-2"
                loading={banksQuery.isFetching}
                onClick={() => void banksQuery.refetch()}
              >
                Try again
              </Button>
            )}

            <div className="mt-4 grid gap-4 sm:grid-cols-2">
              <FormField id="loan-account" label="Account number" error={errorFor('accountNumber')}>
                <Input
                  id="loan-account"
                  value={fields.accountNumber}
                  inputMode="numeric"
                  maxLength={20}
                  autoComplete="off"
                  placeholder="e.g. 00115161234"
                  aria-invalid={errorFor('accountNumber') ? true : undefined}
                  onChange={(e) => setField('accountNumber', e.target.value)}
                  onBlur={() => touch('accountNumber')}
                />
              </FormField>
              <FormField
                id="loan-account-name"
                label="Account name"
                error={errorFor('accountName')}
              >
                <Input
                  id="loan-account-name"
                  value={fields.accountName}
                  maxLength={100}
                  autoComplete="off"
                  placeholder="Name on the bank account"
                  aria-invalid={errorFor('accountName') ? true : undefined}
                  onChange={(e) => setField('accountName', e.target.value)}
                  onBlur={() => touch('accountName')}
                />
              </FormField>
            </div>
            <div className="mt-4 max-w-sm">
              <FormField
                id="loan-mobile"
                label="Mobile number (registered with the bank)"
                error={errorFor('mobile')}
                hint="The bank sends a 6-digit code to this number. The customer needs this phone with them."
              >
                <Input
                  id="loan-mobile"
                  type="tel"
                  value={fields.mobile}
                  inputMode="numeric"
                  maxLength={10}
                  autoComplete="off"
                  placeholder="98XXXXXXXX"
                  aria-invalid={errorFor('mobile') ? true : undefined}
                  onChange={(e) => setField('mobile', e.target.value)}
                  onBlur={() => touch('mobile')}
                />
              </FormField>
            </div>
          </section>

          {/* 3. Plan */}
          <section className="overflow-hidden rounded-lg border border-border bg-surface">
            <div className="p-5 sm:p-6">
              <NumberedHeading n={3}>Payment plan</NumberedHeading>
              {product && plan && (
                <>
                  <div className="grid gap-4 md:grid-cols-[14rem_minmax(0,1fr)]">
                    <div className="flex flex-col justify-between gap-3 rounded-md bg-primary p-4 text-primary-foreground">
                      <div className="flex items-center justify-between gap-2 text-sm">
                        <span>Loan amount</span>
                        <span className="rounded-sm bg-white/15 px-1.5 py-0.5 text-xs font-semibold">
                          {pct(product.financeBps, 2)} financed
                        </span>
                      </div>
                      <div>
                        <p className="text-2xl font-semibold tabular-nums">{rs(plan.loanPaisa)}</p>
                        <p className="text-sm opacity-80">Financed by {bank?.name ?? 'the bank'}</p>
                      </div>
                    </div>
                    <dl className="grid grid-cols-[auto_1fr] gap-x-6 gap-y-1.5 text-sm">
                      <PlanRow label="MRP" value={rs(product.mrpPaisa)} />
                      <PlanRow
                        label="Down payment"
                        value={`${rs(plan.downPaymentPaisa)} (${pct(10_000 - product.financeBps, 2)})`}
                      />
                      <PlanRow label="Tenure" value={`${plan.tenure} months`} />
                      <PlanRow label="Monthly installment" value={rs(plan.emiPaisa)} />
                      <PlanRow label="Interest" value="Rs. 0.00 (0%)" />
                      <PlanRow label="Total payable" value={rs(product.mrpPaisa)} />
                      <PlanRow
                        label="First installment due"
                        value={schedule?.[0]?.dueDate ?? '…'}
                      />
                    </dl>
                  </div>

                  <Button
                    variant="ghost"
                    size="sm"
                    className="mt-4 text-primary"
                    aria-expanded={showSchedule}
                    onClick={() => setShowSchedule((v) => !v)}
                  >
                    <CalendarDays aria-hidden />
                    {showSchedule ? 'Hide installment schedule' : 'View installment schedule'}
                  </Button>
                  {showSchedule && (
                    <div className="mt-2 overflow-x-auto rounded-md border border-border">
                      <Table>
                        <THead>
                          <tr>
                            <Th className="w-12">#</Th>
                            <Th>Due date</Th>
                            <Th className="text-right">Amount</Th>
                          </tr>
                        </THead>
                        <TBody>
                          {schedule ? (
                            schedule.map((item) => (
                              <tr key={item.seq}>
                                <Td className="text-muted">{item.seq}</Td>
                                <Td>{item.dueDate}</Td>
                                <Td className="text-right tabular-nums">
                                  {rs(item.amountPaisa)}
                                  {item.seq === plan.tenure &&
                                    plan.lastEmiPaisa !== plan.emiPaisa && (
                                      <span className="ml-2 rounded-sm bg-accent px-1.5 py-0.5 text-xs text-muted">
                                        adjusted
                                      </span>
                                    )}
                                </Td>
                              </tr>
                            ))
                          ) : (
                            <tr>
                              <Td colSpan={3} className="text-muted">
                                Loading…
                              </Td>
                            </tr>
                          )}
                        </TBody>
                        <TFoot>
                          <tr>
                            <Td colSpan={2} className="font-semibold">
                              Total of installments
                            </Td>
                            <Td className="text-right font-semibold tabular-nums">
                              {rs(plan.loanPaisa)}
                            </Td>
                          </tr>
                        </TFoot>
                      </Table>
                    </div>
                  )}
                </>
              )}
              {submitError && (
                <p
                  role="alert"
                  className="mt-4 rounded-md bg-danger-soft px-3 py-2 text-sm text-danger"
                >
                  {submitError}
                </p>
              )}
            </div>
            <div className="flex flex-wrap items-center gap-3 border-t border-border bg-surface-sunken px-5 py-3 sm:px-6">
              <p className="min-w-56 flex-1 text-sm text-muted">
                The bank texts a 6-digit code to the customer&apos;s mobile to confirm the
                application.
                {missing.length > 0 && (
                  <span className="block text-foreground">
                    Complete the {missing.join(', ')} to continue.
                  </span>
                )}
              </p>
              <Button
                onClick={() => void submit()}
                disabled={missing.length > 0 || !plan || Boolean(bankProblem)}
                loading={submitting}
              >
                <ShieldCheck aria-hidden />
                {submitting ? 'Sending…' : 'Verify details'}
              </Button>
            </div>
          </section>
        </div>

        {/* Summary */}
        <aside
          aria-label="Application summary"
          className="overflow-hidden rounded-lg border border-border bg-surface lg:sticky lg:top-4"
        >
          <div className="bg-brand-gradient px-5 py-4 text-white">
            <p className="text-xs">Application summary</p>
            <p className="font-semibold">{product?.name ?? '–'}</p>
          </div>
          <dl className="divide-y divide-rule text-sm">
            <SummaryRow label="MRP" value={product ? rs(product.mrpPaisa) : '–'} />
            <SummaryRow
              label="Down payment"
              value={plan ? rs(plan.downPaymentPaisa) : '–'}
              highlight
            />
            <SummaryRow label="Loan amount" value={plan ? rs(plan.loanPaisa) : '–'} />
            <SummaryRow label="Plan" value={plan ? `${plan.tenure} × ${rs(plan.emiPaisa)}` : '–'} />
            <SummaryRow label="Bank" value={bank?.name ?? '–'} />
            <SummaryRow label="Customer" value={fields.accountName.trim() || '–'} />
          </dl>
          <p className="flex items-center gap-2 border-t border-border bg-success-soft px-5 py-3 text-sm font-medium text-success">
            <Check className="size-4" aria-hidden />
            0% interest. No hidden charges.
          </p>
        </aside>
      </div>
    </>
  )
}

/** How long LOS asked us to wait before sending another code, if it said */
function retryAfterSeconds(err: unknown) {
  if (!(err instanceof ApiError) || err.status !== 429) return null
  const body = err.body as { retryAfterSeconds?: unknown } | undefined
  return typeof body?.retryAfterSeconds === 'number' ? body.retryAfterSeconds : null
}

function FormField({
  id,
  label,
  error,
  hint,
  children,
}: {
  id: string
  label: string
  error?: string
  hint?: string
  children: ReactNode
}) {
  return (
    <div className="flex flex-col gap-1.5">
      <Label htmlFor={id}>{label}</Label>
      {children}
      {error ? (
        <p className="text-xs font-medium text-danger">{error}</p>
      ) : (
        hint && <p className="text-xs text-muted">{hint}</p>
      )}
    </div>
  )
}

function PlanRow({ label, value }: { label: string; value: string }) {
  return (
    <>
      <dt className="text-muted">{label}</dt>
      <dd className="text-right font-medium tabular-nums">{value}</dd>
    </>
  )
}

function SummaryRow({
  label,
  value,
  highlight = false,
}: {
  label: string
  value: string
  highlight?: boolean
}) {
  return (
    <div
      className={cn(
        'flex items-baseline justify-between gap-4 px-5 py-2.5',
        highlight && 'font-semibold text-primary',
      )}
    >
      <dt className={cn(!highlight && 'text-muted')}>{label}</dt>
      <dd className="text-right tabular-nums">{value}</dd>
    </div>
  )
}
