import {
  Ban,
  CircleCheck,
  KeyRound,
  Lock,
  LockOpen,
  MailWarning,
  SearchX,
  ShieldOff,
  SquarePen,
  Users,
} from 'lucide-react'
import type { ReactNode } from 'react'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { RowMenu, type RowMenuItem } from '@/components/ui/row-menu'
import { Skeleton, SkeletonRows } from '@/components/ui/skeleton'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { cn } from '@/lib/utils'
import { useOrganisationName } from '../organisation'
import { fullName, USER_TYPE_LABELS, type ManagedUser } from '../schemas'
import { CredentialDeliveryBadge, UserStatusBadge } from './user-status-badge'

/** Each action is left out when the signed-in user's role doesn't allow it */
export interface UserActions {
  onEdit?: (user: ManagedUser) => void
  onToggleLock?: (user: ManagedUser) => void
  onToggleStatus?: (user: ManagedUser) => void
  onResetPassword?: (user: ManagedUser) => void
  onResetTwoFactor?: (user: ManagedUser) => void
  /** Emails a fresh password when the first email failed */
  onResendCredentials?: (user: ManagedUser) => void
}

interface UsersTableProps {
  users: ManagedUser[]
  loading?: boolean
  selected: ReadonlySet<string>
  onSelectedChange: (selected: Set<string>) => void
  /** Omit to hide the actions column (user can't manage users) */
  actions?: UserActions
  /** The signed-in user: they can edit their details but not their own access */
  currentUserId?: string
  emptyAction?: ReactNode
  /** Set when a filter hides every user */
  onClearFilters?: () => void
  /** Leave out the organisation, e.g. in a merchant's own dropdown where it's already named */
  hideOrganisation?: boolean
}

const COLUMNS = 8

/** Merchant users show their role; everyone else shows their type */
const roleLabel = (u: ManagedUser) =>
  u.userType === 'merchant' && u.roleName ? u.roleName : USER_TYPE_LABELS[u.userType]

export function UsersTable({
  users,
  loading = false,
  selected,
  onSelectedChange,
  actions,
  currentUserId,
  emptyAction,
  onClearFilters,
  hideOrganisation = false,
}: UsersTableProps) {
  const organisationName = useOrganisationName()
  const selectedOnPage = users.filter((u) => selected.has(u.id)).length
  const allSelected = users.length > 0 && selectedOnPage === users.length

  const toggleAll = () => {
    const next = new Set(selected)
    for (const u of users) {
      if (allSelected) next.delete(u.id)
      else next.add(u.id)
    }
    onSelectedChange(next)
  }

  const toggleOne = (id: string) => {
    const next = new Set(selected)
    if (next.has(id)) next.delete(id)
    else next.add(id)
    onSelectedChange(next)
  }

  if (!loading && users.length === 0) {
    return onClearFilters ? (
      <EmptyState
        icon={<SearchX />}
        title="No users match these filters"
        description="Try another user type, or show all users."
        action={
          <Button variant="outline" onClick={onClearFilters}>
            Show all users
          </Button>
        }
      />
    ) : (
      <EmptyState
        icon={<Users />}
        title="No users yet"
        description="Add the people who need the dashboard. Each gets a temporary password and chooses their own the first time they sign in."
        action={emptyAction}
      />
    )
  }

  // The main super admin can't be locked, deactivated or reset here (2FA is reset on the server)
  const menuItems = (u: ManagedUser): RowMenuItem[] => {
    if (!actions) return []
    const {
      onEdit,
      onResetPassword,
      onResetTwoFactor,
      onResendCredentials,
      onToggleLock,
      onToggleStatus,
    } = actions
    const items: RowMenuItem[] = []
    if (onEdit) items.push({ label: 'Edit details', icon: SquarePen, onSelect: () => onEdit(u) })
    if (u.isProtected || u.id === currentUserId) return items

    if (onResendCredentials && u.credentialDelivery === 'not-delivered') {
      items.push({
        label: 'Resend credentials',
        icon: MailWarning,
        onSelect: () => onResendCredentials(u),
        separated: items.length > 0,
      })
    }

    if (onResetPassword) {
      items.push({
        label: 'Reset password',
        icon: KeyRound,
        onSelect: () => onResetPassword(u),
        separated: items.length > 0,
      })
    }
    // Nothing to reset until they've set up an authenticator
    if (onResetTwoFactor && u.twoFactorEnabled) {
      items.push({
        label: 'Reset two-factor sign-in',
        icon: ShieldOff,
        onSelect: () => onResetTwoFactor(u),
        separated: items.length > 0 && !onResetPassword,
      })
    }
    if (onToggleLock) {
      items.push({
        label: u.locked ? 'Unlock' : 'Lock',
        icon: u.locked ? LockOpen : Lock,
        onSelect: () => onToggleLock(u),
        tone: u.locked ? undefined : 'danger',
        separated: items.length > 0,
      })
    }
    if (onToggleStatus) {
      items.push({
        label: u.status === 'active' ? 'Deactivate' : 'Activate',
        icon: u.status === 'active' ? Ban : CircleCheck,
        onSelect: () => onToggleStatus(u),
        tone: u.status === 'active' ? 'danger' : undefined,
        separated: items.length > 0 && !onToggleLock,
      })
    }
    return items
  }

  const rowMenu = (u: ManagedUser) => {
    const items = menuItems(u)
    return items.length > 0 && <RowMenu label={`Actions for ${u.username}`} items={items} />
  }

  return (
    <>
      {/* Phone: one row per user */}
      <ul className="divide-y divide-rule md:hidden">
        {loading
          ? [1, 2, 3].map((i) => (
              <li key={i} className="flex flex-col gap-2 px-4 py-3">
                <Skeleton className="h-3.5 w-40" />
                <Skeleton className="h-3 w-56" />
              </li>
            ))
          : users.map((u) => (
              <li key={u.id} className="flex items-center gap-3 px-4 py-3">
                <div className="min-w-0 flex-1">
                  <p className="truncate font-medium">{fullName(u)}</p>
                  <p className="truncate text-xs text-muted">
                    {u.username}, {roleLabel(u)}
                    {!hideOrganisation && `, ${organisationName(u)}`}
                  </p>
                  <div className="mt-1 flex flex-wrap gap-1">
                    <UserStatusBadge user={u} />
                    <CredentialDeliveryBadge user={u} />
                  </div>
                </div>
                {rowMenu(u)}
              </li>
            ))}
      </ul>

      {/* Tablet & desktop: table */}
      <div className="hidden md:block">
        <Table>
          <THead>
            <tr>
              <Th className="w-10">
                <Checkbox
                  aria-label="Select all users on this page"
                  checked={allSelected}
                  indeterminate={selectedOnPage > 0 && !allSelected}
                  disabled={users.length === 0}
                  onChange={toggleAll}
                />
              </Th>
              <Th>Name</Th>
              <Th>Username</Th>
              <Th>Contact</Th>
              <Th>Type</Th>
              {!hideOrganisation && <Th>Organisation</Th>}
              <Th>Status</Th>
              {actions && (
                <Th className="w-14">
                  <span className="sr-only">Actions</span>
                </Th>
              )}
            </tr>
          </THead>
          <TBody>
            {loading ? (
              <SkeletonRows
                rows={6}
                columns={COLUMNS - (actions ? 0 : 1) - (hideOrganisation ? 1 : 0)}
              />
            ) : (
              users.map((u) => (
                <tr
                  key={u.id}
                  className={cn(selected.has(u.id) && 'shadow-[inset_3px_0_0_var(--primary)]')}
                >
                  <Td>
                    <Checkbox
                      aria-label={`Select ${u.username}`}
                      checked={selected.has(u.id)}
                      onChange={() => toggleOne(u.id)}
                    />
                  </Td>
                  <Td className="max-w-44 truncate font-medium" title={fullName(u)}>
                    {fullName(u)}
                  </Td>
                  <Td>{u.username}</Td>
                  <Td className="max-w-56">
                    <span className="block truncate" title={u.email}>
                      {u.email}
                    </span>
                    <span className="block text-xs text-muted">{u.phoneNumber}</span>
                  </Td>
                  <Td>
                    <span className="block">{USER_TYPE_LABELS[u.userType]}</span>
                    {u.userType === 'merchant' && u.roleName && (
                      <span className="block text-xs text-muted">{u.roleName}</span>
                    )}
                    {/* Where they work, which limits what they see */}
                    {u.userType === 'merchant' && (
                      <span className="block truncate text-xs text-muted">
                        {[u.branchName, u.outletName].filter(Boolean).join(' · ') ||
                          'Whole merchant'}
                      </span>
                    )}
                  </Td>
                  {!hideOrganisation && (
                    <Td className="max-w-44 truncate" title={organisationName(u)}>
                      {organisationName(u)}
                    </Td>
                  )}
                  <Td>
                    <div className="flex flex-wrap gap-1">
                      <UserStatusBadge user={u} />
                      <CredentialDeliveryBadge user={u} />
                    </div>
                  </Td>
                  {actions && <Td className="py-1.5 text-right">{rowMenu(u)}</Td>}
                </tr>
              ))
            )}
          </TBody>
        </Table>
      </div>
    </>
  )
}
