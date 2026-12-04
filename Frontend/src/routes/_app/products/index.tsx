import { useQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import {
  Ban,
  CircleAlert,
  CircleCheck,
  Package,
  Plus,
  SearchX,
  SquarePen,
  Trash2,
  X,
  type LucideIcon,
} from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { z } from 'zod'
import { Page } from '@/components/layout/page'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { SearchInput } from '@/components/ui/search-input'
import { Segmented } from '@/components/ui/segmented'
import { SkeletonRows } from '@/components/ui/skeleton'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { toast } from '@/components/ui/toast'
import { sessionQueryOptions } from '@/features/auth/api'
import { ProductThumb, rs, SearchSelect } from '@/features/loans'
import { PERMISSIONS, requirePermission, usePermissions } from '@/features/permissions'
import { productCatalogQueryOptions, useProductMutations } from '@/features/products/api'
import { DeviceLockTag } from '@/features/products/components/device-lock-tag'
import { ProductFormDialog } from '@/features/products/components/product-form-dialog'
import type { Product } from '@/features/products/types'
import { formatTransactionDate } from '@/features/transactions'

const searchSchema = z.object({
  category: z.string().optional().catch(undefined),
  brand: z.string().optional().catch(undefined),
  status: z.enum(['active', 'inactive']).optional().catch(undefined),
})
type ProductSearch = z.infer<typeof searchSchema>

export const Route = createFileRoute('/_app/products/')({
  validateSearch: searchSchema,
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.PRODUCTS_READ),
  component: ProductsPage,
})

type StatusFilter = 'all' | 'active' | 'inactive'
const STATUS_OPTIONS: { value: StatusFilter; label: string }[] = [
  { value: 'all', label: 'All' },
  { value: 'active', label: 'Active' },
  { value: 'inactive', label: 'Inactive' },
]

const byName = (a: string, b: string) => a.localeCompare(b, 'en', { sensitivity: 'base' })

type Panel = { mode: 'add' } | { mode: 'edit'; product: Product } | null
type Confirm = { action: 'deactivate' | 'delete'; product: Product } | null

function ProductsPage() {
  const { data: catalog, isPending, isError, refetch } = useQuery(productCatalogQueryOptions)
  const { can } = usePermissions()
  const canAdd = can(PERMISSIONS.PRODUCTS_CREATE)
  const canEdit = can(PERMISSIONS.PRODUCTS_UPDATE)
  const canDelete = can(PERMISSIONS.PRODUCTS_DELETE)
  const canManage = canEdit || canDelete
  // Global products are Fintara's; a merchant changes only its own
  const { data: user } = useQuery(sessionQueryOptions)
  const canChange = (p: Product) => user?.userType === 'super-admin' || p.ownerMerchantId !== null
  const { setActive, remove } = useProductMutations()

  const search = Route.useSearch()
  const navigate = Route.useNavigate()
  const update = (patch: Partial<ProductSearch>) =>
    void navigate({ search: (prev) => ({ ...prev, ...patch }), replace: true })
  const category = search.category ?? ''
  const brand = search.brand ?? ''
  const status: StatusFilter = search.status ?? 'all'
  const setCategory = (v: string) => update({ category: v || undefined })
  const setBrand = (v: string) => update({ brand: v || undefined })
  const setStatus = (v: StatusFilter) => update({ status: v === 'all' ? undefined : v })

  const [q, setQ] = useState('')
  const [panel, setPanel] = useState<Panel>(null)
  const [confirm, setConfirm] = useState<Confirm>(null)

  const all = catalog?.products ?? []
  const categories = [...(catalog?.categories ?? [])].sort((a, b) => byName(a.name, b.name))
  const brands = [...new Set(all.map((p) => p.brand))].sort(byName)
  const text = q.trim().toLowerCase()
  const items = all
    .filter((p) => !category || p.categorySlug === category)
    .filter((p) => !brand || p.brand === brand)
    .filter((p) => status === 'all' || p.active === (status === 'active'))
    .filter(
      (p) =>
        !text ||
        [p.name, p.brand, p.model ?? '', p.sku].some((s) => s.toLowerCase().includes(text)),
    )
    .sort((a, b) => byName(a.name, b.name))
  const filtered = Boolean(text || category || brand || status !== 'all')
  const activeCount = all.filter((p) => p.active).length

  const clear = () => {
    setQ('')
    void navigate({ search: {}, replace: true })
  }

  const activate = async (p: Product) => {
    try {
      await setActive.mutateAsync({ id: p.id, active: true })
      toast.success(`${p.name} is active`)
    } catch (error) {
      toast.error(error instanceof Error ? error.message : 'The product couldn’t be changed.')
    }
  }

  const runConfirm = async () => {
    if (!confirm) return
    const { action, product: p } = confirm
    try {
      if (action === 'deactivate') {
        await setActive.mutateAsync({ id: p.id, active: false })
        toast.success(`${p.name} is inactive`)
      } else {
        await remove.mutateAsync(p.id)
        toast.success(`${p.name} deleted`)
      }
      setConfirm(null)
    } catch (error) {
      toast.error(error instanceof Error ? error.message : 'The product couldn’t be changed.')
      setConfirm(null)
    }
  }

  const rowActions = (p: Product) =>
    canChange(p) ? (
      <div className="flex justify-end gap-1">
        {canEdit && (
          <IconAction
            label={`Edit ${p.name}`}
            icon={SquarePen}
            onClick={() => setPanel({ mode: 'edit', product: p })}
          />
        )}
        {canEdit &&
          (p.active ? (
            <IconAction
              label={`Make ${p.name} inactive`}
              icon={Ban}
              danger
              onClick={() => setConfirm({ action: 'deactivate', product: p })}
            />
          ) : (
            <IconAction
              label={`Make ${p.name} active`}
              icon={CircleCheck}
              onClick={() => void activate(p)}
            />
          ))}
        {canDelete && (
          <IconAction
            label={`Delete ${p.name}`}
            icon={Trash2}
            danger
            onClick={() => setConfirm({ action: 'delete', product: p })}
          />
        )}
      </div>
    ) : (
      <span className="text-xs text-muted" title="Added by Fintara for every merchant">
        Global
      </span>
    )

  const addButton = canAdd && (
    <Button onClick={() => setPanel({ mode: 'add' })}>
      <Plus aria-hidden />
      Add product
    </Button>
  )

  return (
    <Page
      title="Products"
      figures={[
        { label: 'Products', value: catalog ? all.length : '–' },
        { label: 'Active', value: catalog ? activeCount : '–' },
        { label: 'Inactive', value: catalog ? all.length - activeCount : '–' },
      ]}
      toolbar={
        <>
          <SearchInput
            value={q}
            onChange={setQ}
            label="Search products"
            placeholder="Name, brand, model or SKU"
            className="w-full sm:w-72"
          />
          <Segmented label="Status" options={STATUS_OPTIONS} value={status} onChange={setStatus} />
        </>
      }
      actions={addButton}
      flush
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
              ...categories.map((c) => ({ value: c.slug, label: c.name })),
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
              ...brands.map((b) => ({ value: b, label: b })),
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
            description="Try a different name, category, brand or status."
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
            description="Add the products you sell on EMI."
            action={addButton || undefined}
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
              <Th>Status</Th>
              <Th>Updated</Th>
              {canManage && <Th className="text-right">Actions</Th>}
            </tr>
          </THead>
          <TBody>
            {isPending ? (
              <SkeletonRows rows={8} columns={canManage ? 7 : 6} />
            ) : (
              items.map((p) => (
                <tr key={p.id} className="hover:bg-accent/60">
                  <Td className="max-w-72">
                    <span className="flex items-center gap-3">
                      <ProductThumb categorySlug={p.categorySlug} imageUrl={p.imageUrl} />
                      <span className="min-w-0">
                        <span className="flex items-center gap-1.5">
                          <span className="truncate font-medium" title={p.name}>
                            {p.name}
                          </span>
                          {p.deviceLockEnabled && <DeviceLockTag />}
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
                  <Td>
                    <Badge tone={p.active ? 'success' : 'neutral'}>
                      {p.active ? 'Active' : 'Inactive'}
                    </Badge>
                  </Td>
                  <Td className="text-muted">{formatTransactionDate(p.updatedAt)}</Td>
                  {canManage && <Td className="text-right">{rowActions(p)}</Td>}
                </tr>
              ))
            )}
          </TBody>
        </Table>
      )}

      <ProductFormDialog
        open={panel !== null}
        product={panel?.mode === 'edit' ? panel.product : null}
        categories={categories}
        brands={brands}
        onClose={() => setPanel(null)}
      />

      <ConfirmDialog
        open={confirm !== null}
        onClose={() => setConfirm(null)}
        onConfirm={() => void runConfirm()}
        title={
          confirm?.action === 'delete' ? 'Delete this product?' : 'Make this product inactive?'
        }
        description={
          confirm?.action === 'delete'
            ? `${confirm.product.name} will be removed from the list and can’t be sold. Past sales and reports keep it.`
            : `${confirm?.product.name ?? ''} won’t be offered on new loan applications. Past sales and reports keep it.`
        }
        confirmLabel={confirm?.action === 'delete' ? 'Delete' : 'Make inactive'}
        tone="danger"
        pending={setActive.isPending || remove.isPending}
      />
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

function IconAction({
  label,
  icon: Icon,
  onClick,
  danger = false,
}: {
  label: string
  icon: LucideIcon
  onClick: () => void
  danger?: boolean
}) {
  return (
    <Button
      variant="ghost"
      size="icon-sm"
      aria-label={label}
      title={label}
      onClick={onClick}
      className={danger ? 'text-danger hover:bg-danger-soft' : 'text-muted hover:text-primary'}
    >
      <Icon aria-hidden />
    </Button>
  )
}
