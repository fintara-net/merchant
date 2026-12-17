import { useQuery } from '@tanstack/react-query'
import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { CircleAlert, CreditCard, Landmark, QrCode, ShieldCheck, Smartphone } from 'lucide-react'
import { useEffect, useMemo, useState, type ReactNode } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { Input, Label } from '@/components/ui/input'
import { Skeleton } from '@/components/ui/skeleton'
import { EmptyState } from '@/components/ui/table'
import { toast } from '@/components/ui/toast'
import {
  applicationDraft,
  bankMismatch,
  BankBadge,
  BankSelect,
  DiscountField,
  catalogQueryOptions,
  FIELD_NAMES,
  lendingBanksQueryOptions,
  loansApi,
  LosError,
  NumberedHeading,
  ProductPanel,
  ProductThumb,
  SearchSelect,
  pct,
  planFor,
  // quoteQueryOptions (hidden for now, with "First installment due")
  rs,
  useLoanAction,
  readDiscount,
  validateCustomer,
  type ApplyEntry,
  type Catalog,
  type CustomerFields,
  type DiscountKind,
  type PaymentMethod,
} from '@/features/loans'
import { saleOutletsOf, usePlaces } from '@/features/organisations'
import { Logo } from '@/components/brand/logo'
import { PERMISSIONS, requirePermission } from '@/features/permissions'
import { byName, cn } from '@/lib/utils'

export const Route = createFileRoute('/_app/digital-lending/loans/apply')({
  // Running an application needs "Add" on Digital Lending
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.LENDING_CREATE),
  component: ApplyPage,
})

const DEFAULT_TENURE = 6
const EMPTY: CustomerFields = { bankId: '', accountNumber: '', accountName: '', mobile: '' }
/* Hidden for now, with the "Fill sample customer" button.
   Made-up customer for the demo flow only (it never reaches LOS); doesn't end in 0, so approved.
const SAMPLE = {
  accountNumber: '00115161234',
  accountName: 'Ram Bahadur Thapa',
  mobile: '9841234521',
}
*/

/** The first screen of a sale: product, plan and the customer's bank details */
function ApplyPage() {
  const { data: catalog, isPending, isError, refetch } = useQuery(catalogQueryOptions)
  // "Edit details" or "Try another bank" may have sent us here; a later visit starts empty
  const [entry, setEntry] = useState<ApplyEntry | null>(() => applicationDraft.peek())
  // Cancelling the application starts a fresh, empty form
  const [formKey, setFormKey] = useState(0)
  useEffect(() => applicationDraft.consumed(), [])

  return (
    <Page title="New Loan Application" panel={false}>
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
        <ApplyForm
          key={formKey}
          catalog={catalog}
          entry={entry}
          onCancel={() => {
            setEntry(null)
            setFormKey((k) => k + 1)
            toast.success('Application cancelled')
          }}
        />
      )}
    </Page>
  )
}

function ApplyForm({
  catalog,
  entry,
  onCancel,
}: {
  catalog: Catalog
  entry: ApplyEntry | null
  /** Clears the page after the user confirms */
  onCancel: () => void
}) {
  const navigate = useNavigate()
  const run = useLoanAction()

  const start = entry?.kind === 'restore' ? entry.draft : entry
  // Every list on the page is in A–Z order
  const sorted = useMemo(
    () => ({
      categories: [...catalog.categories].sort((a, b) => byName(a.name, b.name)),
      brands: [...catalog.brands].sort(byName),
      products: [...catalog.products].sort((a, b) => byName(a.name, b.name)),
    }),
    [catalog],
  )
  const startProduct = catalog.products.some((p) => p.id === start?.productId)
    ? start?.productId
    : sorted.products[0]?.id

  const [category, setCategory] = useState('')
  const [brand, setBrand] = useState('')
  const [productId, setProductId] = useState(startProduct ?? '')
  const [tenure, setTenure] = useState(start?.tenure ?? DEFAULT_TENURE)
  // An EMI loan (customer account, bank and plan), or by VCC (bank and plan, no account)
  const [method, setMethod] = useState<PaymentMethod>('LOAN')
  const vcc = method === 'VCC'
  // Where it's sold: chosen by everyone but an outlet manager, whose outlet the server uses
  const sale = saleOutletsOf(usePlaces())
  const [outletId, setOutletId] = useState(start?.outletId ?? '')
  const outletError =
    sale.choose && !sale.outlets.some((o) => o.id === outletId)
      ? 'Choose the outlet making this sale.'
      : undefined
  const [outletTouched, setOutletTouched] = useState(false)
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
  const [submitting, setSubmitting] = useState(false)
  const [submitError, setSubmitError] = useState<string | null>(null)
  const [confirmingCancel, setConfirmingCancel] = useState(false)
  // The discount box shows only once the store says there's a discount
  const startDiscount = entry?.kind === 'restore' ? (entry.draft.discountPaisa ?? 0) : 0
  const [hasDiscount, setHasDiscount] = useState(startDiscount > 0)
  // A flat amount ("1500.50") or a percentage of the MRP ("5"); a restored draft is in rupees
  const [discountKind, setDiscountKind] = useState<DiscountKind>('amount')
  const [discountText, setDiscountText] = useState(
    startDiscount > 0 ? String(startDiscount / 100) : '',
  )

  const products = useMemo(
    () =>
      sorted.products.filter(
        (p) => (!category || p.categorySlug === category) && (!brand || p.brand === brand),
      ),
    [sorted, category, brand],
  )
  const product = products.find((p) => p.id === productId) ?? products[0]
  const banksQuery = useQuery(lendingBanksQueryOptions)
  const liveBanks = useMemo(
    () => [...(banksQuery.data ?? [])].sort((a, b) => byName(a.name, b.name)),
    [banksQuery.data],
  )
  const bank = liveBanks.find((b) => b.id === fields.bankId)
  // The EMIs the chosen bank offers (as in the demo); a bank the demo doesn't list keeps the
  // product's own plans
  const bankTenures = bank ? tenuresFor(bank.code) : null
  // On screen only for now: the plans are worked out on the MRP less the discount, but the
  // application is still made at the full MRP
  const discount = readDiscount(
    hasDiscount ? discountText : '',
    discountKind,
    product?.mrpPaisa ?? 0,
  )
  const discountPaisa = discount.error ? 0 : discount.paisa
  const tenures = bankTenures?.tenures ?? product?.plans.map((p) => p.tenure) ?? []
  const plans = product
    ? tenures.map((t) => planFor(product.mrpPaisa - discountPaisa, product.financeBps, t))
    : []
  const plan =
    plans.find((p) => p.tenure === tenure) ??
    plans.find((p) => p.tenure === DEFAULT_TENURE) ??
    plans[0]
  // Demo banks carry lending rules (tenures, loan limits); real LOS banks don't yet
  const unfitFor = (id: string) => {
    const rules = catalog.banks.find((b) => b.id === id)
    return rules && plan ? bankMismatch(rules, plan) : null
  }
  const bankProblem = bank ? unfitFor(bank.id) : null

  /* Hidden for now, with "First installment due" in the payment plan.
  const { data: quote } = useQuery({
    ...quoteQueryOptions(product?.id ?? '', plan?.tenure ?? 0),
    enabled: Boolean(product && plan),
  })
  const schedule =
    quote && product && plan && quote.productId === product.id && quote.plan.tenure === plan.tenure
      ? quote.schedule
      : null
  */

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

  /* Hidden for now, with the "Fill sample customer" button.
  const fillSample = () => {
    const sampleBank = liveBanks.find((b) => b.id !== excludeBankId && !unfitFor(b.id))
    setFields({ ...SAMPLE, bankId: fields.bankId || sampleBank?.id || '' })
    setServerErrors({})
  }
  */

  const submit = async () => {
    setTouched({ bankId: true, accountNumber: true, accountName: true, mobile: true })
    setOutletTouched(true)
    if (!product || !plan || missing.length || bankProblem || discount.error || outletError) return
    const input = {
      productId: product.id,
      tenure: plan.tenure,
      bankId: fields.bankId,
      accountNumber: fields.accountNumber,
      accountName: fields.accountName.trim(),
      mobile: fields.mobile,
      ...(discountPaisa > 0 ? { discountPaisa } : {}),
      ...(sale.choose ? { outletId } : {}),
    }
    if (!bank) return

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
      setSubmitError(err instanceof Error ? err.message : 'Something went wrong. Please try again.')
      setSubmitting(false)
    }
  }

  /** By VCC: the gateway makes the down payment QR at once, with no account details or credit check */
  const submitVcc = async () => {
    setTouched((t) => ({ ...t, bankId: true }))
    setOutletTouched(true)
    if (!product || !plan || !bank || bankProblem || discount.error || outletError) return
    setSubmitting(true)
    setSubmitError(null)
    try {
      const app = await run(() =>
        loansApi.startVccSale({
          productId: product.id,
          tenure: plan.tenure,
          bankId: bank.id,
          ...(discountPaisa > 0 ? { discountPaisa } : {}),
          ...(sale.choose ? { outletId } : {}),
        }),
      )
      void navigate({
        to: '/digital-lending/loans/applications/$applicationId',
        params: { applicationId: app.id },
      })
    } catch (err) {
      if (err instanceof LosError) setServerErrors(err.fields)
      setSubmitError(err instanceof Error ? err.message : 'Something went wrong. Please try again.')
      setSubmitting(false)
    }
  }

  const discountField = (
    <DiscountField
      enabled={hasDiscount}
      onEnabledChange={(on) => {
        setHasDiscount(on)
        // Unticking drops the discount
        if (!on) setDiscountText('')
      }}
      kind={discountKind}
      onKindChange={(kind) => {
        setDiscountKind(kind)
        setDiscountText('')
      }}
      text={discountText}
      onTextChange={setDiscountText}
      paisa={discount.paisa}
      error={discount.error}
    />
  )

  return (
    <>
      {excludeBankId && (
        <p className="rounded-md border-l-4 border-primary bg-surface px-4 py-3 text-sm">
          The customer wasn&apos;t eligible at the last bank. Choose another bank and enter the
          customer&apos;s account at that bank.
        </p>
      )}
      {/* As in the demo: the form on the left, the chosen product on the right (wide screens) */}
      <div className="grid items-start gap-4 lg:grid-cols-[minmax(0,1fr)_21rem]">
        <div className="flex min-w-0 flex-col gap-4">
          {/* How the customer pays: an EMI loan, or by VCC */}
          {!excludeBankId && (
            <section className="rounded-lg border border-border bg-surface p-5 sm:p-6">
              <h2 className="mb-3 text-base font-semibold">Payment Option</h2>
              <div
                role="radiogroup"
                aria-label="Payment option"
                className="grid gap-3 sm:grid-cols-2"
              >
                <PaymentOption
                  checked={!vcc}
                  onSelect={() => setMethod('LOAN')}
                  icon={<Landmark aria-hidden className="size-5" />}
                  title="EMI loan"
                  text="The customer's bank finances it; pay a down payment now and EMIs monthly."
                />
                <PaymentOption
                  checked={vcc}
                  onSelect={() => setMethod('VCC')}
                  icon={<CreditCard aria-hidden className="size-5" />}
                  title="Pay by VCC"
                  text="Pick the bank and plan; the down payment is a QR and the VCC pays the EMIs. No account details or credit check."
                />
              </div>
            </section>
          )}

          {/* 1. Product */}
          <section className="rounded-lg border border-border bg-surface p-5 sm:p-6">
            <NumberedHeading n={1}>Choose a Product</NumberedHeading>
            {sale.choose && (
              <div className="mb-4">
                <FormField
                  id="loan-outlet"
                  label="Outlet"
                  error={(outletTouched ? outletError : undefined) ?? serverErrors.outletId}
                >
                  <SearchSelect
                    id="loan-outlet"
                    value={outletId}
                    onChange={(v) => {
                      setOutletId(v)
                      setOutletTouched(true)
                    }}
                    searchPlaceholder="Search outlets"
                    options={[
                      { value: '', label: 'Choose an outlet' },
                      ...sale.outlets.map((o) => ({ value: o.id, label: o.label })),
                    ]}
                  />
                </FormField>
              </div>
            )}
            {sale.fixed && (
              <p className="mb-4 text-sm text-muted">
                Selling at <span className="font-medium text-foreground">{sale.fixed}</span>
              </p>
            )}
            <div className="grid gap-4 sm:grid-cols-2">
              <FormField id="loan-category" label="Category">
                <SearchSelect
                  id="loan-category"
                  value={category}
                  onChange={(v) => {
                    setCategory(v)
                    setProductId('')
                  }}
                  searchPlaceholder="Search categories"
                  options={[
                    { value: '', label: 'All Categories' },
                    ...sorted.categories.map((c) => ({ value: c.slug, label: c.name })),
                  ]}
                />
              </FormField>
              <FormField id="loan-brand" label="Brand">
                <SearchSelect
                  id="loan-brand"
                  value={brand}
                  onChange={(v) => {
                    setBrand(v)
                    setProductId('')
                  }}
                  searchPlaceholder="Search brands"
                  options={[
                    { value: '', label: 'All Brands' },
                    ...sorted.brands.map((b) => ({ value: b, label: b })),
                  ]}
                />
              </FormField>
            </div>
            <div className="mt-4">
              <FormField
                id="loan-product"
                label="Product"
                error={products.length ? undefined : 'No products match these filters.'}
              >
                <SearchSelect
                  id="loan-product"
                  value={product?.id ?? ''}
                  onChange={setProductId}
                  placeholder="Choose a product"
                  searchPlaceholder="Search products, brands or models"
                  emptyText="No products match."
                  options={products.map((p) => ({
                    value: p.id,
                    label: p.name,
                    sub: `${p.categoryName} · ${p.brand}`,
                    aside: rs(p.mrpPaisa),
                    search: `${p.name} ${p.brand} ${p.sku} ${p.categoryName}`,
                    thumb: <ProductThumb categorySlug={p.categorySlug} imageUrl={p.imageUrl} />,
                  }))}
                />
              </FormField>
            </div>

            {/* The chosen product: name, model, MRP and its key specs (the panel on the right
              shows the specs on wide screens) */}
            {product && (
              <div className="mt-4 flex flex-col gap-2.5 rounded-md bg-surface-sunken p-4">
                <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-1">
                  <div className="min-w-0 flex-[1_1_12rem]">
                    <p className="font-semibold">{product.name}</p>
                    {product.model && <p className="text-xs text-muted">Model {product.model}</p>}
                  </div>
                  <div className="flex items-baseline gap-1.5 sm:block sm:text-right">
                    <p className="text-xs text-muted">MRP</p>
                    <p className="font-semibold tabular-nums">{rs(product.mrpPaisa)}</p>
                  </div>
                </div>
                {/* What the bank finances and what the store collects, highlighted as in the
                  payment plan (after any discount, for the chosen number of EMIs) */}
                {plan && (
                  <dl className="grid gap-2 sm:grid-cols-2">
                    <div className="rounded-md border border-border px-3 py-2 text-highlight-ink">
                      <dt className="text-xs">
                        EMI Loan Amount ({pct(product.financeBps)} Financed)
                      </dt>
                      <dd className="font-bold tabular-nums">{rs(plan.loanPaisa)}</dd>
                    </div>
                    <div className="rounded-md bg-highlight px-3 py-2 text-highlight-ink">
                      <dt className="text-xs">
                        Minimum Down Payment ({pct(10_000 - product.financeBps)})
                      </dt>
                      <dd className="font-bold tabular-nums">{rs(plan.downPaymentPaisa)}</dd>
                    </div>
                  </dl>
                )}
                {product.specs && product.specs.length > 0 && (
                  <ul aria-label="Key specs" className="flex flex-wrap gap-1.5 lg:hidden">
                    {product.specs.map((spec) => (
                      <li
                        key={spec}
                        className="rounded-sm border border-border bg-surface px-2 py-0.5 text-xs"
                      >
                        {spec}
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            )}
          </section>

          <>
            {/* 2. Customer */}
            <section className="rounded-lg border border-border bg-surface p-5 sm:p-6">
              <div className="flex items-start justify-between gap-3">
                <NumberedHeading n={2}>
                  {vcc ? 'Customer Bank' : 'Customer Bank Details'}
                </NumberedHeading>
              </div>

              <div className="grid gap-4 sm:grid-cols-2">
                <div>
                  <FormField
                    id="loan-bank"
                    label="Bank"
                    error={
                      banksQuery.isError
                        ? banksQuery.error.message
                        : (errorFor('bankId') ?? bankProblem ?? undefined)
                    }
                  >
                    {/* Bank picker with each bank's logo in the list (features/loans/components/bank-select.tsx) */}
                    <BankSelect
                      id="loan-bank"
                      banks={liveBanks}
                      value={fields.bankId}
                      disabled={banksQuery.isPending || banksQuery.isError}
                      invalid={Boolean(errorFor('bankId') ?? bankProblem)}
                      placeholder={
                        banksQuery.isPending
                          ? 'Loading banks…'
                          : liveBanks.length === 0
                            ? 'No banks are available right now'
                            : 'Choose the customer’s bank'
                      }
                      unavailable={(b) =>
                        b.id === excludeBankId
                          ? 'Not eligible for this customer right now'
                          : unfitFor(b.id)
                            ? 'Plan not offered'
                            : null
                      }
                      onChange={(id) => {
                        setField('bankId', id)
                        touch('bankId')
                      }}
                    />
                    {/* Previous bank field: a plain <select> with the chosen bank's logo beside it.
              <div className="flex items-center gap-3">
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
                {bank && <BankBadge bank={bank} className="h-11 w-28 border border-border px-2" />}
              </div>
              */}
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
                </div>
                {!vcc && (
                  <>
                    <FormField
                      id="loan-account"
                      label="Account Number"
                      error={errorFor('accountNumber')}
                    >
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
                      label="Account Name"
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
                    <FormField
                      id="loan-mobile"
                      label="Mobile Number (Registered with the Bank)"
                      error={errorFor('mobile')}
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
                  </>
                )}
              </div>
            </section>

            {/* 3. Installment plan: the plans the chosen bank offers for this product */}
            <section className="rounded-lg border border-border bg-surface p-5 sm:p-6">
              <NumberedHeading n={3}>Installment Plan</NumberedHeading>
              {!bank || !product || !plan ? (
                <p className="flex items-center gap-3 rounded-md bg-surface-sunken p-4 text-sm text-muted">
                  <Landmark aria-hidden className="size-5 shrink-0 text-primary" />
                  Choose the customer&apos;s bank in step 2 to see the installment plans it offers.
                </p>
              ) : (
                <>
                  <div className="flex items-center gap-3 rounded-md border border-border p-3">
                    <BankBadge bank={bank} className="h-9 w-20 border border-border px-1.5" />
                    <div className="min-w-0">
                      <p className="truncate font-semibold">{bank.name}</p>
                      {bankTenures && (
                        <p className="text-xs text-muted">EMI Tenure: {bankTenures.text}</p>
                      )}
                    </div>
                  </div>
                  <div className="mt-4">{discountField}</div>
                  <p className="mt-2 text-xs text-muted">
                    Down payment {pct(10_000 - product.financeBps)}, {pct(product.financeBps)}{' '}
                    financed.
                  </p>

                  {/* Phones: a card per plan */}
                  <div
                    role="radiogroup"
                    aria-label="Installment plan"
                    className="mt-3 grid grid-cols-2 gap-3 sm:hidden"
                  >
                    {plans.map((p) => {
                      const on = p.tenure === plan.tenure
                      return (
                        <label
                          key={p.tenure}
                          className={cn(
                            'flex cursor-pointer flex-col gap-1 rounded-md border p-3 text-sm transition-colors',
                            on ? 'border-primary ring-1 ring-primary' : 'border-border',
                          )}
                        >
                          <span className="flex items-center gap-2">
                            <input
                              type="radio"
                              name="tenure-m"
                              checked={on}
                              onChange={() => setTenure(p.tenure)}
                              className="accent-primary"
                            />
                            <span className="font-semibold">{p.tenure} EMIs</span>
                          </span>
                          <span className="whitespace-nowrap tabular-nums">
                            {rs(p.emiPaisa)}
                            <span className="text-xs text-muted"> / month</span>
                          </span>
                          <span className="text-xs whitespace-nowrap text-muted tabular-nums">
                            Down {rs(p.downPaymentPaisa)}
                          </span>
                        </label>
                      )
                    })}
                  </div>

                  {/* Wider screens: the plans as a table */}
                  <div className="mt-3 hidden overflow-x-auto rounded-md border border-border sm:block">
                    <table className="w-full text-sm" aria-label="Installment plan">
                      <thead className="bg-surface-sunken text-xs text-muted">
                        <tr>
                          <th className="px-3 py-2 text-left font-medium">Number of EMIs</th>
                          <th className="px-3 py-2 text-right font-medium">MRP</th>
                          {hasDiscount && (
                            <th className="px-3 py-2 text-right font-medium">Discount</th>
                          )}
                          <th className="px-3 py-2 text-right font-medium">
                            Down Payment ({pct(10_000 - product.financeBps)})
                          </th>
                          <th className="px-3 py-2 text-right font-medium">
                            EMI Loan Amount ({pct(product.financeBps)})
                          </th>
                          <th className="px-3 py-2 text-right font-medium">Monthly Installment</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-rule">
                        {plans.map((p) => {
                          const on = p.tenure === plan.tenure
                          return (
                            <tr
                              key={p.tenure}
                              onClick={() => setTenure(p.tenure)}
                              className={cn(
                                'cursor-pointer whitespace-nowrap tabular-nums transition-colors',
                                on ? 'bg-primary/5 font-semibold' : 'hover:bg-accent',
                              )}
                            >
                              <td className="px-3 py-2.5">
                                <label className="flex cursor-pointer items-center gap-2">
                                  <input
                                    type="radio"
                                    name="tenure"
                                    checked={on}
                                    onChange={() => setTenure(p.tenure)}
                                    aria-label={`${p.tenure} EMIs`}
                                    className="accent-primary"
                                  />
                                  {p.tenure}
                                </label>
                              </td>
                              <td className="px-3 py-2.5 text-right">{rs(product.mrpPaisa)}</td>
                              {hasDiscount && (
                                <td className="px-3 py-2.5 text-right">{rs(discountPaisa)}</td>
                              )}
                              <td className="px-3 py-2.5 text-right">{rs(p.downPaymentPaisa)}</td>
                              <td className="px-3 py-2.5 text-right">{rs(p.loanPaisa)}</td>
                              <td className="px-3 py-2.5 text-right">{rs(p.emiPaisa)}</td>
                            </tr>
                          )
                        })}
                      </tbody>
                    </table>
                  </div>

                  <p className="mt-3 text-sm text-muted">
                    The customer pays{' '}
                    <span className="font-semibold text-foreground">
                      {rs(plan.downPaymentPaisa)}
                    </span>{' '}
                    now and{' '}
                    <span className="font-semibold text-foreground">{rs(plan.emiPaisa)}</span> a
                    month for {plan.tenure} months.
                  </p>
                </>
              )}
            </section>

            {/* 4. Payment plan: the card and the summary, then send */}
            <section className="overflow-hidden rounded-lg border border-border bg-surface">
              <div className="p-5 sm:p-6">
                <NumberedHeading n={4}>Payment Plan</NumberedHeading>
                <div className="grid gap-5 md:grid-cols-[22rem_minmax(0,1fr)] md:items-stretch">
                  <PlanCard
                    loanAmount={plan ? rs(plan.loanPaisa) : '–'}
                    bank={bank ?? null}
                    accountName={vcc ? 'Paid by VCC' : fields.accountName.trim()}
                    accountNumber={vcc ? '' : fields.accountNumber}
                  />
                  <div aria-label="Application summary">
                    <h3 className="mb-2 text-sm font-semibold">Application Summary</h3>
                    <dl className="divide-y divide-rule overflow-hidden rounded-lg border border-border text-sm">
                      <PlanRow label="Product" value={product?.name ?? '–'} />
                      <PlanRow label="MRP" value={product ? rs(product.mrpPaisa) : '–'} />
                      {hasDiscount && (
                        <PlanRow label="Discount" value={product ? rs(discountPaisa) : '–'} />
                      )}
                      <PlanRow
                        label={`Minimum Down Payment (${product ? pct(10_000 - product.financeBps) : '–'})`}
                        value={plan ? rs(plan.downPaymentPaisa) : '–'}
                        highlight
                      />
                      <PlanRow
                        label={`EMI Loan Amount (${product ? pct(product.financeBps) : '–'} Financed)`}
                        value={plan ? rs(plan.loanPaisa) : '–'}
                      />
                      <PlanRow label="Number of EMIs" value={plan ? String(plan.tenure) : '–'} />
                      <PlanRow label="Monthly Installment" value={plan ? rs(plan.emiPaisa) : '–'} />
                      {vcc && <PlanRow label="Down Payment Paid By" value="VCC (QR)" />}
                      {/* Hidden for now
                    <PlanRow
                      label="First installment due"
                      value={schedule?.[0]?.dueDate ?? '…'}
                    /> */}
                    </dl>
                  </div>
                </div>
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
                <Button
                  variant="danger"
                  disabled={submitting}
                  onClick={() => setConfirmingCancel(true)}
                >
                  Cancel application
                </Button>
                <p className="min-w-56 flex-1 text-sm text-muted">
                  {vcc && !bank ? (
                    'Choose the customer’s bank to continue.'
                  ) : !vcc && missing.length > 0 ? (
                    <>Complete the {missing.join(', ')} to continue.</>
                  ) : discount.error ? (
                    'Check the discount to continue.'
                  ) : vcc ? (
                    'The customer scans the QR and pays the down payment from their VCC.'
                  ) : (
                    <span className="text-muted">
                      A verification code will be sent to the customer&apos;s mobile number.
                    </span>
                  )}
                </p>
                {vcc ? (
                  <Button
                    onClick={() => void submitVcc()}
                    disabled={!bank || !plan || Boolean(bankProblem) || Boolean(discount.error)}
                    loading={submitting}
                    size="lg"
                  >
                    <QrCode aria-hidden />
                    {submitting ? 'Generating…' : 'Generate QR'}
                  </Button>
                ) : (
                  <Button
                    onClick={() => void submit()}
                    disabled={
                      missing.length > 0 || !plan || Boolean(bankProblem) || Boolean(discount.error)
                    }
                    loading={submitting}
                    size="lg"
                  >
                    <ShieldCheck aria-hidden />
                    {submitting ? 'Sending…' : 'Submit details'}
                  </Button>
                )}
              </div>
            </section>
          </>
        </div>

        {product && (
          <ProductPanel product={product} className="sticky top-[72px] hidden lg:block" />
        )}
      </div>

      <ConfirmDialog
        open={confirmingCancel}
        onClose={() => setConfirmingCancel(false)}
        onConfirm={() => {
          setConfirmingCancel(false)
          onCancel()
        }}
        tone="danger"
        title="Cancel This Application?"
        description="The details entered on this page will be cleared."
        confirmLabel="Yes, cancel"
      />
    </>
  )
}

/** One payment option: a card with a radio, its icon, name and what it means */
function PaymentOption({
  checked,
  onSelect,
  icon,
  title,
  text,
}: {
  checked: boolean
  onSelect: () => void
  icon: ReactNode
  title: string
  text: string
}) {
  return (
    <label
      className={cn(
        'flex cursor-pointer items-start gap-3 rounded-md border p-3.5 text-sm transition-colors',
        checked
          ? 'border-primary bg-primary/5 ring-1 ring-primary'
          : 'border-border hover:bg-accent',
      )}
    >
      <input
        type="radio"
        name="payment-option"
        checked={checked}
        onChange={onSelect}
        className="mt-1 accent-primary"
      />
      <span className="mt-0.5 text-primary">{icon}</span>
      <span className="min-w-0">
        <span className="block font-semibold">{title}</span>
        <span className="block text-xs text-muted">{text}</span>
      </span>
    </label>
  )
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

/** One line of the Application Summary; the down payment to collect is highlighted, as in the demo */
function PlanRow({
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
        'flex items-baseline justify-between gap-4 px-3.5 py-2',
        highlight && 'bg-highlight font-bold text-highlight-ink',
      )}
    >
      <dt className={cn(!highlight && 'text-muted')}>{label}</dt>
      <dd className={cn('text-right tabular-nums', !highlight && 'font-medium')}>{value}</dd>
    </div>
  )
}

/** The EMI counts the demo offers; each bank offers those within its range */
const TENURE_STEPS = [3, 6, 9, 12, 18]

/** Each bank's EMI range, by bank code, from the OneBNPL LOS demo */
const BANK_TENURE_RANGES: Record<string, [min: number, max: number]> = {
  GLBBNPKA: [3, 18],
  SIDDNPKA: [3, 12],
  NMBBNPKA: [3, 12],
  LXBLNPKA: [3, 18],
  PRVUNPKA: [3, 12],
  KMBLNPKA: [3, 12],
  SNMANPKA: [3, 12],
  MBLNNPKA: [3, 9],
  CTZNNPKA: [3, 18],
  MALANPKA: [3, 18],
  HIMANPKA: [3, 18],
  NABILNPKA: [3, 12],
  SCBLNPKA: [6, 18],
  NEBLNPKA: [3, 18],
}

/** The EMIs a bank offers and how to say it ("3-18 Months"), or null for a bank the demo doesn't list */
function tenuresFor(code: string) {
  const range = BANK_TENURE_RANGES[code.toUpperCase()]
  if (!range) return null
  const [min, max] = range
  return { tenures: TENURE_STEPS.filter((t) => t >= min && t <= max), text: `${min}-${max} Months` }
}

/** The account number as on a card: all but the last 4 digits hidden, in groups of 4 from the end */
function cardNumber(accountNumber: string) {
  const digits = accountNumber.replace(/\D/g, '')
  if (!digits) return 'XXXX XXXX XXXX'
  const masked = digits.length > 4 ? 'X'.repeat(digits.length - 4) + digits.slice(-4) : digits
  const groups: string[] = []
  for (let end = masked.length; end > 0; end -= 4)
    groups.unshift(masked.slice(Math.max(0, end - 4), end))
  return groups.join(' ')
}

/**
 * The payment plan as a bank card, as in the demo: the customer's bank (top left) and OneBNPL
 * (top right) on white, the account number, the customer's name, and the loan. Credit-card
 * proportions (85.6 × 54 mm).
 */
function PlanCard({
  loanAmount,
  bank,
  accountName,
  accountNumber,
}: {
  loanAmount: string
  bank: { code: string; name: string } | null
  accountName: string
  accountNumber: string
}) {
  const name = accountName.toUpperCase()
  return (
    // Card proportions on phones; beside the summary it takes the summary's height
    <div
      aria-label="Payment plan card"
      className="@container relative flex aspect-[1.586] w-full max-w-[22rem] flex-col justify-between overflow-hidden rounded-2xl bg-brand-gradient px-5 py-[18px] text-white shadow-[var(--primary-glow)] md:aspect-auto md:h-full"
    >
      {/* A soft glow and ring, as on a card */}
      <span
        aria-hidden
        className="absolute -top-[70px] -right-[60px] size-[220px] rounded-full bg-white/10"
      />
      <span
        aria-hidden
        className="absolute -bottom-[110px] -left-[50px] size-[250px] rounded-full border-[30px] border-white/5"
      />

      <div className="relative flex items-center justify-between gap-3">
        {bank ? (
          <BankBadge
            bank={bank}
            className="h-9 max-w-[58%] min-w-[76px] shadow-[0_2px_8px_rgb(15_23_42/0.18)]"
          />
        ) : (
          <span className="grid h-9 min-w-[76px] place-items-center rounded-lg border border-dashed border-white/60 bg-white/10 px-2.5 text-xs font-semibold text-white">
            Customer&apos;s Bank
          </span>
        )}
        <span className="rounded-full bg-white px-2.5 py-1.5 shadow-[0_2px_8px_rgb(15_23_42/0.18)]">
          <Logo className="h-3" />
        </span>
      </div>

      <p
        aria-label="Account number"
        className={cn(
          'relative text-[clamp(12px,4.6cqi,17px)] leading-[22px] font-semibold tracking-[0.14em] whitespace-nowrap tabular-nums [text-shadow:0_1px_1px_rgb(0_0_0/0.2)]',
          !accountNumber && 'text-white/80',
        )}
      >
        {cardNumber(accountNumber)}
      </p>

      <div className="relative flex items-end justify-between gap-3">
        <div className="min-w-0">
          <p
            className={cn(
              'truncate text-sm font-semibold tracking-[0.06em]',
              !name && 'text-white/80',
            )}
          >
            {name || 'CUSTOMER NAME'}
          </p>
          <p className="mt-0.5 text-xs">*Subject to approval</p>
        </div>
        <div className="shrink-0 text-right">
          <p className="text-xs tracking-[0.02em]">Loan Amount*</p>
          <p className="text-[clamp(14px,5.2cqi,19px)] leading-6 font-bold whitespace-nowrap tabular-nums">
            {loanAmount}
          </p>
        </div>
      </div>
    </div>
  )
}
