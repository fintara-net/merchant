import { useNavigate } from '@tanstack/react-router'
import {
  Ban,
  ChevronDown,
  ChevronRight,
  CircleCheck,
  ClipboardCheck,
  ClipboardList,
  SearchX,
  SquarePen,
  Store,
  UserCog,
} from 'lucide-react'
import { Fragment, useState, type ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { Badge } from '@/components/ui/badge'
import { RowMenu, type RowMenuItem } from '@/components/ui/row-menu'
import { SortableTh, useSort } from '@/components/ui/sortable-th'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { IssuingBankStatusBadge as StatusBadge } from '@/features/issuing-banks/components/status-badge'
import { ONBOARDING_STATUS_LABELS, type Merchant } from '../schemas'
import { MerchantBranches } from './merchant-branches'

type SortKey = 'name' | 'merchantCode' | 'status'

interface MerchantsTableProps {
  merchants: Merchant[]
  /** Omit to hide "Edit details" (e.g. user can't manage merchants) */
  onEdit?: (merchant: Merchant) => void
  /** Opens the merchant's onboarding: to continue a draft or approve a submission */
  onOpenOnboarding?: (merchant: Merchant) => void
  /** Activates or deactivates an onboarded merchant */
  onToggleActive?: (merchant: Merchant) => void
  /** Shown when there are no merchants at all */
  emptyAction?: ReactNode
  /** Show "Manage users" (needs access to the Users page) */
  canManageUsers?: boolean
  /** Set when a search or filter hides every merchant */
  onClearFilters?: () => void
}

export function MerchantsTable({
  merchants,
  onEdit,
  onOpenOnboarding,
  onToggleActive,
  emptyAction,
  canManageUsers = false,
  onClearFilters,
}: MerchantsTableProps) {
  const navigate = useNavigate()
  // Merchants whose branches are showing
  const [expanded, setExpanded] = useState<ReadonlySet<string>>(new Set())
  const toggleBranches = (id: string) =>
    setExpanded((open) => {
      const next = new Set(open)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  const { sorted, sort, toggle } = useSort<Merchant, SortKey>(
    merchants,
    { key: 'name', direction: 'asc' },
    (merchant, key) => merchant[key],
  )

  if (merchants.length === 0) {
    return onClearFilters ? (
      <EmptyState
        icon={<SearchX />}
        title="No merchants match your search"
        description="Try a different name, code or email, or clear the filters."
        action={
          <Button variant="outline" onClick={onClearFilters}>
            Clear filters
          </Button>
        }
      />
    ) : (
      <EmptyState
        icon={<Store />}
        title="No merchants yet"
        description="Onboard a merchant, then create its admins and staff in User management once it's approved."
        action={emptyAction}
      />
    )
  }

  const menuItems = (merchant: Merchant): RowMenuItem[] => {
    // Until onboarding is finished, finishing it is the only thing to do
    if (merchant.onboardingStatus !== 'active') {
      return onOpenOnboarding
        ? [
            {
              label:
                merchant.onboardingStatus === 'draft'
                  ? 'Continue onboarding'
                  : 'Review and approve',
              icon: merchant.onboardingStatus === 'draft' ? ClipboardList : ClipboardCheck,
              onSelect: () => onOpenOnboarding(merchant),
            },
          ]
        : []
    }
    return [
      ...onboardedMenuItems(merchant),
      ...(onToggleActive
        ? [
            {
              label: merchant.status === 'active' ? 'Deactivate' : 'Activate',
              icon: merchant.status === 'active' ? Ban : CircleCheck,
              onSelect: () => onToggleActive(merchant),
              tone: merchant.status === 'active' ? ('danger' as const) : undefined,
              separated: true,
            },
          ]
        : []),
    ]
  }

  const onboardedMenuItems = (merchant: Merchant): RowMenuItem[] => [
    ...(onEdit
      ? [{ label: 'Edit details', icon: SquarePen, onSelect: () => onEdit(merchant) }]
      : []),
    ...(canManageUsers
      ? [
          {
            label: 'Manage users',
            icon: UserCog,
            onSelect: () => void navigate({ to: '/users', search: { merchant: merchant.id } }),
          },
        ]
      : []),
  ]
  const hasActions = !!onEdit || !!onOpenOnboarding || !!onToggleActive || canManageUsers
  const menu = (merchant: Merchant) => {
    const items = menuItems(merchant)
    return items.length > 0 && <RowMenu label={`Actions for ${merchant.name}`} items={items} />
  }

  return (
    <>
      {/* Tablet & desktop: table */}
      <div className="hidden md:block">
        <Table>
          <THead>
            <tr>
              <Th className="w-12">
                <span className="sr-only">Branches</span>
              </Th>
              <SortableTh column="name" sort={sort} onSort={toggle}>
                Merchant
              </SortableTh>
              <SortableTh column="merchantCode" sort={sort} onSort={toggle}>
                Code
              </SortableTh>
              <Th>PAN/VAT</Th>
              <Th>Contact</Th>
              <SortableTh column="status" sort={sort} onSort={toggle}>
                Status
              </SortableTh>
              {hasActions && (
                <Th className="w-14">
                  <span className="sr-only">Actions</span>
                </Th>
              )}
            </tr>
          </THead>
          <TBody>
            {sorted.map((merchant) => {
              const open = expanded.has(merchant.id)
              return (
                <Fragment key={merchant.id}>
                  <tr>
                    <Td className="py-1.5 pr-0">
                      <ExpandButton
                        open={open}
                        controls={`branches-${merchant.id}`}
                        name={merchant.name}
                        onToggle={() => toggleBranches(merchant.id)}
                      />
                    </Td>
                    <Td className="max-w-56 truncate font-medium" title={merchant.name}>
                      {merchant.name}
                    </Td>
                    <Td className="tracking-wide">{merchant.merchantCode}</Td>
                    <Td>{merchant.panNumber}</Td>
                    <Td className="max-w-56">
                      <span className="block truncate" title={merchant.email}>
                        {merchant.email}
                      </span>
                      <span className="block text-xs text-muted">{merchant.phoneNumber}</span>
                    </Td>
                    <Td>
                      <MerchantStatus merchant={merchant} />
                    </Td>
                    {hasActions && <Td className="py-1.5 text-right">{menu(merchant)}</Td>}
                  </tr>
                  {open && (
                    <tr className="bg-surface-sunken hover:bg-surface-sunken">
                      <td
                        id={`branches-${merchant.id}`}
                        colSpan={hasActions ? 7 : 6}
                        className="px-4 py-3 pl-14"
                      >
                        <MerchantBranches merchantId={merchant.id} />
                      </td>
                    </tr>
                  )}
                </Fragment>
              )
            })}
          </TBody>
        </Table>
      </div>

      {/* Phone: one row per merchant */}
      <ul className="divide-y divide-rule md:hidden">
        {sorted.map((merchant) => {
          const open = expanded.has(merchant.id)
          return (
            <li key={merchant.id}>
              <div className="flex items-center gap-2 px-2 py-3 pr-4">
                <ExpandButton
                  open={open}
                  controls={`branches-phone-${merchant.id}`}
                  name={merchant.name}
                  onToggle={() => toggleBranches(merchant.id)}
                />
                <div className="min-w-0 flex-1">
                  <p className="truncate font-medium">{merchant.name}</p>
                  <div className="mt-1 flex flex-wrap items-center gap-2">
                    <span className="text-xs tracking-wide text-muted">
                      {merchant.merchantCode}
                    </span>
                    <MerchantStatus merchant={merchant} />
                  </div>
                  <p className="mt-1 truncate text-xs text-muted">{merchant.email}</p>
                </div>
                {menu(merchant)}
              </div>
              {open && (
                <div id={`branches-phone-${merchant.id}`} className="bg-surface-sunken px-4 py-3">
                  <MerchantBranches merchantId={merchant.id} />
                </div>
              )}
            </li>
          )
        })}
      </ul>
    </>
  )
}

/** Active or inactive once onboarded; until then, how far onboarding has got */
function MerchantStatus({ merchant }: { merchant: Merchant }) {
  return merchant.onboardingStatus === 'active' ? (
    <StatusBadge status={merchant.status} />
  ) : (
    <Badge tone="warning">{ONBOARDING_STATUS_LABELS[merchant.onboardingStatus]}</Badge>
  )
}

/** The disclosure arrow that shows or hides a merchant's branches */
function ExpandButton({
  open,
  controls,
  name,
  onToggle,
}: {
  open: boolean
  controls: string
  name: string
  onToggle: () => void
}) {
  const Icon = open ? ChevronDown : ChevronRight
  return (
    <button
      type="button"
      aria-expanded={open}
      aria-controls={controls}
      aria-label={`${open ? 'Hide' : 'Show'} branches of ${name}`}
      title={open ? 'Hide branches' : 'Show branches'}
      onClick={onToggle}
      className="inline-flex size-8 items-center justify-center rounded-md text-muted hover:bg-accent hover:text-foreground"
    >
      <Icon className="size-4" />
    </button>
  )
}
