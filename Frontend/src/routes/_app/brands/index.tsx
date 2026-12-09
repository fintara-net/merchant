import { useQuery } from '@tanstack/react-query'
import { createFileRoute, Link } from '@tanstack/react-router'
import { BadgeCheck, CircleAlert, Plus, SearchX, SquarePen, Trash2 } from 'lucide-react'
import { useState } from 'react'
import { Page } from '@/components/layout/page'
import { Button } from '@/components/ui/button'
import { ConfirmDialog } from '@/components/ui/confirm-dialog'
import { IconAction } from '@/components/ui/icon-action'
import { SearchInput } from '@/components/ui/search-input'
import { SkeletonRows } from '@/components/ui/skeleton'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { toast } from '@/components/ui/toast'
import { PERMISSIONS, requirePermission, usePermissions } from '@/features/permissions'
import {
  BrandFormDialog,
  brandsQueryOptions,
  productCatalogQueryOptions,
  useBrandMutations,
  type Brand,
} from '@/features/products'
import { byName } from '@/lib/utils'

export const Route = createFileRoute('/_app/brands/')({
  beforeLoad: ({ context }) => requirePermission(context.queryClient, PERMISSIONS.BRANDS_READ),
  component: BrandsPage,
})

type Panel = { mode: 'add' } | { mode: 'edit'; brand: Brand } | null

const productsLabel = (n: number) => `${n} ${n === 1 ? 'product' : 'products'}`

/** One brand list shared by every merchant; merchant roles see it, Fintara manages it */
function BrandsPage() {
  const { data: brands, isPending, isError, refetch } = useQuery(brandsQueryOptions)
  const { can } = usePermissions()
  const canSeeProducts = can(PERMISSIONS.PRODUCTS_READ)
  const { data: catalog } = useQuery({ ...productCatalogQueryOptions, enabled: canSeeProducts })
  const canAdd = can(PERMISSIONS.BRANDS_CREATE)
  const canEdit = can(PERMISSIONS.BRANDS_UPDATE)
  const canDelete = can(PERMISSIONS.BRANDS_DELETE)
  const canManage = canEdit || canDelete
  const { remove } = useBrandMutations()

  const [q, setQ] = useState('')
  const [panel, setPanel] = useState<Panel>(null)
  const [deleting, setDeleting] = useState<Brand | null>(null)

  const all = brands ?? []
  const counts = new Map<string, number>()
  for (const p of catalog?.products ?? []) counts.set(p.brand, (counts.get(p.brand) ?? 0) + 1)
  const countOf = (name: string) => counts.get(name) ?? 0

  const text = q.trim().toLowerCase()
  const items = all
    .filter((b) => !text || b.name.toLowerCase().includes(text) || b.slug.includes(text))
    .sort((a, b) => byName(a.name, b.name))

  const runDelete = async () => {
    if (!deleting) return
    try {
      await remove.mutateAsync(deleting.slug)
      toast.success(`${deleting.name} deleted`)
    } catch (error) {
      toast.error(error instanceof Error ? error.message : 'The brand couldn’t be deleted.')
    }
    setDeleting(null)
  }

  const addButton = canAdd && (
    <Button onClick={() => setPanel({ mode: 'add' })}>
      <Plus aria-hidden />
      Add brand
    </Button>
  )
  const columns = 1 + (canSeeProducts ? 1 : 0) + (canManage ? 1 : 0)

  return (
    <Page
      title="Brands"
      figures={[
        { label: 'Brands', value: brands ? all.length : '–' },
        ...(canSeeProducts
          ? [{ label: 'Products', value: catalog ? catalog.products.length : '–' }]
          : []),
      ]}
      toolbar={
        <SearchInput
          value={q}
          onChange={setQ}
          label="Search brands"
          placeholder="Brand name"
          className="w-full sm:w-72"
        />
      }
      actions={addButton}
      flush
    >
      {isError ? (
        <EmptyState
          icon={<CircleAlert />}
          title="Couldn't load brands"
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
            title="No Brands Match"
            description="Try a different name."
            action={
              <Button variant="outline" onClick={() => setQ('')}>
                Clear search
              </Button>
            }
          />
        ) : (
          <EmptyState
            icon={<BadgeCheck />}
            title="No Brands Yet"
            description="Add a brand, then add its products."
            action={addButton || undefined}
          />
        )
      ) : (
        <Table className="whitespace-nowrap">
          <THead>
            <tr>
              <Th>Brand</Th>
              {canSeeProducts && <Th className="text-right">Products</Th>}
              {canManage && <Th className="text-right">Actions</Th>}
            </tr>
          </THead>
          <TBody>
            {isPending ? (
              <SkeletonRows rows={4} columns={columns} />
            ) : (
              items.map((b) => {
                const count = countOf(b.name)
                return (
                  <tr key={b.slug} className="hover:bg-accent/60">
                    <Td>
                      <span className="block truncate font-medium">{b.name}</span>
                      <span className="block text-xs text-muted">{b.slug}</span>
                    </Td>
                    {canSeeProducts && (
                      <Td className="text-right tabular-nums">
                        {count ? (
                          <Link
                            to="/products"
                            search={{ brand: b.name }}
                            title={`See the ${productsLabel(count)} of ${b.name}`}
                            className="font-medium text-primary hover:underline"
                          >
                            {count}
                          </Link>
                        ) : (
                          <span className="text-muted">0</span>
                        )}
                      </Td>
                    )}
                    {canManage && (
                      <Td className="text-right">
                        <div className="flex justify-end gap-1">
                          {canEdit && (
                            <IconAction
                              label={`Edit ${b.name}`}
                              icon={SquarePen}
                              onClick={() => setPanel({ mode: 'edit', brand: b })}
                            />
                          )}
                          {canDelete && (
                            <IconAction
                              label={
                                count
                                  ? `${b.name} has ${productsLabel(count)}, so it can’t be deleted`
                                  : `Delete ${b.name}`
                              }
                              icon={Trash2}
                              danger
                              disabled={count > 0}
                              onClick={() => setDeleting(b)}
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

      <BrandFormDialog
        open={panel !== null}
        brand={panel?.mode === 'edit' ? panel.brand : null}
        onClose={() => setPanel(null)}
      />

      <ConfirmDialog
        open={deleting !== null}
        onClose={() => setDeleting(null)}
        onConfirm={() => void runDelete()}
        title="Delete this brand?"
        description={`${deleting?.name ?? ''} will be removed. It has no products.`}
        confirmLabel="Delete"
        tone="danger"
        pending={remove.isPending}
      />
    </Page>
  )
}
