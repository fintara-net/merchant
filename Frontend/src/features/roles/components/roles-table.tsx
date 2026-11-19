import { Ban, CircleCheck, Eye, SearchX, ShieldCheck, SquarePen, Trash2 } from 'lucide-react'
import type { ReactNode } from 'react'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { RowMenu, type RowMenuItem } from '@/components/ui/row-menu'
import { EmptyState, Table, TBody, Td, Th, THead } from '@/components/ui/table'
import { ROLE_AUDIENCE_LABELS, type PermissionArea, type Role } from '../schemas'

export interface RoleActions {
  onView: (role: Role) => void
  /** Omit when the user can't edit roles */
  onEdit?: (role: Role) => void
  onToggleActive?: (role: Role) => void
  /** Omit when the user can't delete roles */
  onDelete?: (role: Role) => void
}

interface RolesTableProps {
  roles: Role[]
  areas: PermissionArea[]
  actions: RoleActions
  emptyAction?: ReactNode
  /** Set when a search hides every role */
  onClearSearch?: () => void
}

function RoleStatus({ role }: { role: Role }) {
  return role.isActive ? (
    <Badge tone="success">Active</Badge>
  ) : (
    <Badge tone="neutral">Inactive</Badge>
  )
}

function RoleKind({ role }: { role: Role }) {
  if (role.isLocked) return <Badge tone="warning">Locked</Badge>
  if (role.isBuiltIn) return <Badge tone="brand">Built-in</Badge>
  return null
}

export function RolesTable({ roles, areas, actions, emptyAction, onClearSearch }: RolesTableProps) {
  if (roles.length === 0) {
    return onClearSearch ? (
      <EmptyState
        icon={<SearchX />}
        title="No roles match your search"
        description="Try a different role name."
        action={
          <Button variant="outline" onClick={onClearSearch}>
            Clear search
          </Button>
        }
      />
    ) : (
      <EmptyState
        icon={<ShieldCheck />}
        title="No roles yet"
        description="Create a role, then give it to users in User management."
        action={emptyAction}
      />
    )
  }

  const areaNames = (role: Role) =>
    areas
      .filter((area) => role.permissions[area.code]?.length)
      .map((area) => area.name)
      .join(', ')

  const menuItems = (role: Role): RowMenuItem[] => {
    const items: RowMenuItem[] = []
    if (role.isLocked || !actions.onEdit) {
      items.push({ label: 'View permissions', icon: Eye, onSelect: () => actions.onView(role) })
    } else {
      const { onEdit } = actions
      items.push({ label: 'Edit role', icon: SquarePen, onSelect: () => onEdit(role) })
    }
    if (!role.isLocked && actions.onToggleActive) {
      const { onToggleActive } = actions
      items.push({
        label: role.isActive ? 'Deactivate' : 'Activate',
        icon: role.isActive ? Ban : CircleCheck,
        onSelect: () => onToggleActive(role),
        tone: role.isActive ? 'danger' : undefined,
        separated: true,
      })
    }
    if (!role.isBuiltIn && actions.onDelete) {
      const { onDelete } = actions
      items.push({
        label: 'Delete',
        icon: Trash2,
        onSelect: () => onDelete(role),
        tone: 'danger',
      })
    }
    return items
  }

  return (
    <>
      {/* Tablet & desktop: table */}
      <div className="hidden md:block">
        <Table>
          <THead>
            <tr>
              <Th>Role</Th>
              <Th>Applies to</Th>
              <Th>Permissions</Th>
              <Th className="text-right">Users</Th>
              <Th>Status</Th>
              <Th className="w-14">
                <span className="sr-only">Actions</span>
              </Th>
            </tr>
          </THead>
          <TBody>
            {roles.map((role) => (
              <tr key={role.id}>
                <Td className="max-w-64">
                  <span className="flex items-center gap-2">
                    <span className="truncate font-medium" title={role.name}>
                      {role.name}
                    </span>
                    <RoleKind role={role} />
                  </span>
                  {role.description && (
                    <span className="block truncate text-xs text-muted" title={role.description}>
                      {role.description}
                    </span>
                  )}
                </Td>
                <Td>{ROLE_AUDIENCE_LABELS[role.appliesTo]}</Td>
                <Td className="max-w-56 truncate" title={areaNames(role)}>
                  {areaNames(role) || <span className="text-muted">None</span>}
                </Td>
                <Td className="text-right">{role.userCount}</Td>
                <Td>
                  <RoleStatus role={role} />
                </Td>
                <Td className="py-1.5 text-right">
                  <RowMenu label={`Actions for ${role.name}`} items={menuItems(role)} />
                </Td>
              </tr>
            ))}
          </TBody>
        </Table>
      </div>

      {/* Phone: one row per role */}
      <ul className="divide-y divide-rule md:hidden">
        {roles.map((role) => (
          <li key={role.id} className="flex items-center gap-3 px-4 py-3">
            <div className="min-w-0 flex-1">
              <p className="truncate font-medium">{role.name}</p>
              <p className="mt-0.5 truncate text-xs text-muted">
                {ROLE_AUDIENCE_LABELS[role.appliesTo]}, {role.userCount}{' '}
                {role.userCount === 1 ? 'user' : 'users'}
              </p>
              <div className="mt-1 flex flex-wrap items-center gap-2">
                <RoleStatus role={role} />
                <RoleKind role={role} />
              </div>
            </div>
            <RowMenu label={`Actions for ${role.name}`} items={menuItems(role)} />
          </li>
        ))}
      </ul>
    </>
  )
}
