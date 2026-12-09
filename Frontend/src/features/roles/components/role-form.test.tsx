import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { PermissionArea, Role } from '../schemas'
import { RoleForm } from './role-form'

const areas: PermissionArea[] = [
  {
    code: 'users',
    name: 'Users',
    allowedForMerchants: true,
    actions: [
      { key: 'read', label: 'View' },
      { key: 'create', label: 'Add' },
    ],
    bankActions: ['read'],
  },
  {
    code: 'lending',
    name: 'Digital Lending',
    allowedForMerchants: true,
    actions: [{ key: 'read', label: 'View' }],
    bankActions: [],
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

  it('offers the Bank role only what bank users can use', () => {
    renderForm(role('bank'))

    const users = screen.getByRole('group', { name: 'Users' })
    expect(within(users).getByRole('checkbox', { name: 'View' })).toBeEnabled()
    expect(within(users).getByRole('checkbox', { name: 'Add' })).toBeDisabled()
    expect(within(users).queryByText('Select all')).not.toBeInTheDocument()
    const lending = screen.getByRole('group', { name: 'Digital Lending' })
    expect(within(lending).getByText('Not used by banks')).toBeInTheDocument()
    expect(within(lending).getByRole('checkbox', { name: 'View' })).toBeDisabled()
  })

  it('asks nothing about branches or outlets: that is chosen per user', () => {
    renderForm(role('merchant'))
    expect(screen.queryByLabelText('Covers')).not.toBeInTheDocument()
  })
})
