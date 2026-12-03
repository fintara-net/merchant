import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link } from '@tanstack/react-router'
import { CircleAlert, Plus, SearchX, SquarePen, Tags, Trash2, type LucideIcon } from 'lucide-react'
import { useState } from 'react'
import { Page } from '@/components/layout/page'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { SearchInput } from '@/components/ui/search-input'
import { SkeletonRows } from '@/components/ui/skeleton'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { toast } from '@/components/ui/toast'
import { ProductThumb } from '@/features/loans'
import { PERMISSIONS, requirePermission, usePermissions } from '@/features/permissions'
import { productCatalogQueryOptions, useCategoryMutations } from '@/features/products/api'
import { CategoryFormDialog } from '@/features/products/components/category-form-dialog'
import type { Category } from '@/features/products/types'

export const Route = createFileRoute('/_app/categories/')({
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.CATEGORIES_READ),
  component: CategoriesPage,
})

type Panel = { mode: 'add' } | { mode: 'edit'; category: Category } | null

const byName = (a: string, b: string) => a.localeCompare(b, 'en', { sensitivity: 'base' })
const productsLabel = (n: number) => `${n} ${n === 1 ? 'product' : 'products'}`

function CategoriesPage() {
  const { data: catalog, isPending, isError, refetch } = useQuery(productCatalogQueryOptions)
  const { can } = usePermissions()
  const canAdd = can(PERMISSIONS.CATEGORIES_CREATE)
  const canEdit = can(PERMISSIONS.CATEGORIES_UPDATE)
  const canDelete = can(PERMISSIONS.CATEGORIES_DELETE)
  const canManage = canEdit || canDelete
  const { remove } = useCategoryMutations()

  const [q, setQ] = useState('')
  const [panel, setPanel] = useState<Panel>(null)
  const [deleting, setDeleting] = useState<Category | null>(null)

  const all = catalog?.categories ?? []
  const products = catalog?.products ?? []
  const counts = new Map<string, number>()
  for (const p of products) counts.set(p.categorySlug, (counts.get(p.categorySlug) ?? 0) + 1)
  const countOf = (slug: string) => counts.get(slug) ?? 0

  const text = q.trim().toLowerCase()
  const items = all
    .filter((c) => !text || c.name.toLowerCase().includes(text) || c.slug.includes(text))
    .sort((a, b) => byName(a.name, b.name))

  const runDelete = async () => {
    if (!deleting) return
    try {
      await remove.mutateAsync(deleting.slug)
      toast.success(`${deleting.name} deleted`)
    } catch (error) {
      toast.error(error instanceof Error ? error.message : 'The category couldn’t be deleted.')
    }
    setDeleting(null)
  }

  const addButton = canAdd && (
    <Button onClick={() => setPanel({ mode: 'add' })}>
      <Plus aria-hidden />
      Add category
    </Button>
  )

  return (
    <Page
      title="Categories"
      figures={[
        { label: 'Categories', value: catalog ? all.length : '–' },
        { label: 'Use IMEI', value: catalog ? all.filter((c) => c.needsImei).length : '–' },
        { label: 'Products', value: catalog ? products.length : '–' },
      ]}
      toolbar={
        <SearchInput
          value={q}
          onChange={setQ}
          label="Search categories"
          placeholder="Category name"
          className="w-full sm:w-72"
        />
      }
      actions={addButton}
      flush
    >
      {isError ? (
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't load categories"
          description="Check your connection, then try again."
          action={
            <Button variant="outline" onClick={() => void refetch()}>
              Try again
            </Button>
          }
        />
      ) : !isPending && items.length === 0 ? (
        text ? (
          <EmptyState
            icon={<SearchX />}
            title="No Categories Match"
            description="Try a different name."
            action={
              <Button variant="outline" onClick={() => setQ('')}>
                Clear search
              </Button>
            }
          />
        ) : (
          <EmptyState
            icon={<Tags />}
            title="No Categories Yet"
            description="Add a category, then add its products."
            action={addButton || undefined}
          />
        )
      ) : (
        <Table className="whitespace-nowrap">
          <THead>
            <tr>
              <Th>Category</Th>
              <Th>Units</Th>
              <Th className="text-right">Products</Th>
              {canManage && <Th className="text-right">Actions</Th>}
            </tr>
          </THead>
          <TBody>
            {isPending ? (
              <SkeletonRows rows={4} columns={canManage ? 4 : 3} />
            ) : (
              items.map((c) => {
                const count = countOf(c.slug)
                return (
                  <tr key={c.slug} className="hover:bg-accent/60">
                    <Td>
                      <span className="flex items-center gap-3">
                        <ProductThumb categorySlug={c.slug} />
                        <span className="min-w-0">
                          <span className="block truncate font-medium">{c.name}</span>
                          <span className="block text-xs text-muted">{c.slug}</span>
                        </span>
                      </span>
                    </Td>
                    <Td>
                      <Badge tone="neutral">{c.needsImei ? 'IMEI Number' : 'Serial Number'}</Badge>
                    </Td>
                    <Td className="text-right tabular-nums">
                      {count ? (
                        <Link
                          to="/products"
                          search={{ category: c.slug }}
                          title={`See the ${productsLabel(count)} in ${c.name}`}
                          className="font-medium text-primary hover:underline"
                        >
                          {count}
                        </Link>
                      ) : (
                        <span className="text-muted">0</span>
                      )}
                    </Td>
                    {canManage && (
                      <Td className="text-right">
                        <div className="flex justify-end gap-1">
                          {canEdit && (
                            <IconAction
                              label={`Edit ${c.name}`}
                              icon={SquarePen}
                              onClick={() => setPanel({ mode: 'edit', category: c })}
                            />
                          )}
                          {canDelete && (
                            <IconAction
                              label={
                                count
                                  ? `${c.name} has ${productsLabel(count)}, so it can’t be deleted`
                                  : `Delete ${c.name}`
                              }
                              icon={Trash2}
                              danger
                              disabled={count > 0}
                              onClick={() => setDeleting(c)}
                            />
                          )}
                        </div>
                      </Td>
                    )}
                  </tr>
                )
              })
            )}
          </TBody>
        </Table>
      )}

      <CategoryFormDialog
        open={panel !== null}
        category={panel?.mode === 'edit' ? panel.category : null}
        onClose={() => setPanel(null)}
      />

      <ConfirmDialog
        open={deleting !== null}
        onClose={() => setDeleting(null)}
        onConfirm={() => void runDelete()}
        title="Delete this category?"
        description={`${deleting?.name ?? ''} will be removed. It has no products.`}
        confirmLabel="Delete"
        tone="danger"
        pending={remove.isPending}
      />
    </Page>
  )
}

function IconAction({
  label,
  icon: Icon,
  onClick,
  danger = false,
  disabled = false,
}: {
  label: string
  icon: LucideIcon
  onClick: () => void
  danger?: boolean
  disabled?: boolean
}) {
  const button = (
    <Button
      variant="ghost"
      size="icon-sm"
      aria-label={label}
      title={disabled ? undefined : label}
      disabled={disabled}
      onClick={onClick}
      className={danger ? 'text-danger hover:bg-danger-soft' : 'text-muted hover:text-primary'}
    >
      <Icon aria-hidden />
    </Button>
  )
  return disabled ? <span title={label}>{button}</span> : button
}
