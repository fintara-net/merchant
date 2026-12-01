import { useQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { CircleAlert, Package, SearchX, X } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { SearchInput } from '@/components/ui/search-input'
import { SkeletonRows } from '@/components/ui/skeleton'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import {
  catalogQueryOptions,
  pct,
  ProductThumb,
  rs,
  SearchSelect,
  type Product,
} from '@/features/loans'

export const Route = createFileRoute('/_app/digital-lending/products/')({
  component: ProductsPage,
})

/** A–Z, ignoring case */
const byName = (a: string, b: string) => a.localeCompare(b, 'en', { sensitivity: 'base' })

/** The lowest monthly installment: the plan with the most EMIs */
const lowestEmi = (p: Product) =>
  p.plans.reduce<Product['plans'][number] | undefined>(
    (low, plan) => (!low || plan.tenure > low.tenure ? plan : low),
    undefined,
  )

/** The products the store sells on EMI: the same list the new loan application offers */
function ProductsPage() {
  const { data: catalog, isPending, isError, refetch } = useQuery(catalogQueryOptions)
  const [q, setQ] = useState('')
  const [category, setCategory] = useState('')
  const [brand, setBrand] = useState('')

  const all = catalog?.products ?? []
  const text = q.trim().toLowerCase()
  const items = all
    .filter((p) => !category || p.categorySlug === category)
    .filter((p) => !brand || p.brand === brand)
    .filter(
      (p) =>
        !text ||
        [p.name, p.brand, p.model ?? '', p.sku].some((s) => s.toLowerCase().includes(text)),
    )
    .sort((a, b) => byName(a.name, b.name))
  const filtered = Boolean(text || category || brand)
  const clear = () => {
    setQ('')
    setCategory('')
    setBrand('')
  }

  return (
    <Page
      title="Products"
      flush
      toolbar={
        <SearchInput
          value={q}
          onChange={setQ}
          label="Search products"
          placeholder="Name, brand, model or SKU"
          className="w-full sm:w-72"
        />
      }
    >
      <div className="grid gap-3 border-b border-rule px-4 py-3 sm:grid-cols-3 sm:px-5">
        <Filter id="filter-category" label="Category">
          <SearchSelect
            id="filter-category"
            value={category}
            onChange={setCategory}
            searchPlaceholder="Search categories"
            options={[
              { value: '', label: 'All Categories' },
              ...[...(catalog?.categories ?? [])]
                .sort((a, b) => byName(a.name, b.name))
                .map((c) => ({ value: c.slug, label: c.name })),
            ]}
          />
        </Filter>
        <Filter id="filter-brand" label="Brand">
          <SearchSelect
            id="filter-brand"
            value={brand}
            onChange={setBrand}
            searchPlaceholder="Search brands"
            options={[
              { value: '', label: 'All Brands' },
              ...[...(catalog?.brands ?? [])].sort(byName).map((b) => ({ value: b, label: b })),
            ]}
          />
        </Filter>
        {filtered && (
          <div className="flex items-end">
            <Button variant="ghost" size="sm" onClick={clear}>
              <X aria-hidden />
              Clear filters
            </Button>
          </div>
        )}
      </div>

      {isError ? (
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't load products"
          description="Check your connection, then try again."
          action={
            <Button variant="outline" onClick={() => void refetch()}>
              Try again
            </Button>
          }
        />
      ) : !isPending && items.length === 0 ? (
        filtered ? (
          <EmptyState
            icon={<SearchX />}
            title="No Products Match"
            description="Try a different name, category or brand."
            action={
              <Button variant="outline" onClick={clear}>
                Clear filters
              </Button>
            }
          />
        ) : (
          <EmptyState
            icon={<Package />}
            title="No Products Yet"
            description="The products you sell on EMI will show here."
          />
        )
      ) : (
        <Table className="whitespace-nowrap">
          <THead>
            <tr>
              <Th>Product</Th>
              <Th>Category</Th>
              <Th>Brand</Th>
              <Th className="text-right">MRP (NPR)</Th>
              <Th className="text-right">Down Payment</Th>
              <Th className="text-right">EMI From</Th>
            </tr>
          </THead>
          <TBody>
            {isPending ? (
              <SkeletonRows rows={8} columns={6} />
            ) : (
              items.map((p) => {
                const low = lowestEmi(p)
                return (
                  <tr key={p.id} className="hover:bg-accent/60">
                    <Td className="max-w-72">
                      <span className="flex items-center gap-3">
                        <ProductThumb categorySlug={p.categorySlug} />
                        <span className="min-w-0">
                          <span className="block truncate font-medium" title={p.name}>
                            {p.name}
                          </span>
                          <span className="block text-xs text-muted">
                            {p.model ? `${p.model} · ` : ''}
                            {p.sku}
                          </span>
                        </span>
                      </span>
                    </Td>
                    <Td>{p.categoryName}</Td>
                    <Td>{p.brand}</Td>
                    <Td className="text-right font-semibold tabular-nums">{rs(p.mrpPaisa)}</Td>
                    <Td className="text-right tabular-nums">
                      {rs(low?.downPaymentPaisa ?? 0)}
                      <span className="block text-xs text-muted">{pct(10_000 - p.financeBps)}</span>
                    </Td>
                    <Td className="text-right tabular-nums">
                      {low ? (
                        <>
                          {rs(low.emiPaisa)}
                          <span className="block text-xs text-muted">× {low.tenure} months</span>
                        </>
                      ) : (
                        '–'
                      )}
                    </Td>
                  </tr>
                )
              })
            )}
          </TBody>
        </Table>
      )}
    </Page>
  )
}

function Filter({ id, label, children }: { id: string; label: string; children: ReactNode }) {
  return (
    <div className="flex min-w-0 flex-col gap-1.5">
      <label htmlFor={id} className="text-sm font-medium">
        {label}
      </label>
      {children}
    </div>
  )
}
