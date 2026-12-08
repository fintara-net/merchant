import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { PermissionArea, Role } from '../schemas'
import { RoleForm } from './role-form'

const areas: PermissionArea[] = [
  {
    code: 'users',
    name: 'Users',
    allowedForMerchants: true,
    actions: [{ key: 'read', label: 'View' }],
  },
]

const role = (appliesTo: Role['appliesTo']): Role => ({
  id: 'r1',
  code: appliesTo === 'fintara' ? 'super-admin' : 'custom-1',
  name: appliesTo === 'fintara' ? 'Super Admin' : 'Cashier',
  description: null,
  appliesTo,
  isBuiltIn: appliesTo === 'fintara',
  isActive: true,
  userCount: 1,
  permissions: { users: ['read'] },
})

const renderForm = (r: Role) =>
  render(
    <RoleForm
      role={r}
      areas={areas}
      submitLabel="Save"
      onSubmit={async () => {}}
      onCancel={() => {}}
    />,
  )

describe('RoleForm', () => {
  it('tells the editor the Super Admin always keeps full access, whatever is ticked', () => {
    renderForm(role('fintara'))

    expect(screen.getByText(/always has full access/i)).toBeInTheDocument()
  })

  it('shows no such note on other roles, whose ticks are what they get', () => {
    renderForm(role('merchant'))

    expect(screen.queryByText(/always has full access/i)).not.toBeInTheDocument()
  })
})
