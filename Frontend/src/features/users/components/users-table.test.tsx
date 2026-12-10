import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { organisationOptionsQueryOptions } from '@/features/organisations'
import type { CredentialDelivery, ManagedUser } from '../schemas'
import { UsersTable, type UserActions } from './users-table'

const user = (credentialDelivery: CredentialDelivery): ManagedUser => ({
  id: 'u1',
  username: 'sita',
  firstName: 'Sita',
  middleName: null,
  lastName: 'Sharma',
  email: 'sita@example.test',
  phoneNumber: '9800000000',
  userType: 'bank',
  bankId: 'b1',
  merchantId: null,
  status: 'active',
  locked: false,
  isProtected: false,
  twoFactorEnabled: false,
  credentialDelivery,
  roleCode: null,
  roleName: null,
  branchId: null,
  branchName: null,
  outletId: null,
  outletName: null,
})

function renderTable(u: ManagedUser, actions: UserActions = {}) {
  const client = new QueryClient()
  client.setQueryData(organisationOptionsQueryOptions.queryKey, { banks: [], merchants: [] })
  render(
    <QueryClientProvider client={client}>
      <UsersTable users={[u]} selected={new Set()} onSelectedChange={() => {}} actions={actions} />
    </QueryClientProvider>,
  )
}

// jsdom has no Popover API: the row menu closes itself with hidePopover()
HTMLElement.prototype.hidePopover ??= function hidePopover() {}

const desktopRow = () => screen.getAllByRole('row')[1]!

describe('UsersTable credentials delivery', () => {
  it.each([
    ['pending', 'Sending credentials…'],
    ['not-delivered', 'Credentials not delivered'],
  ] as const)('shows %s', (delivery, label) => {
    renderTable(user(delivery))

    expect(within(desktopRow()).getByText(label)).toBeInTheDocument()
  })

  it.each(['not-emailed', 'delivered'] as const)('shows nothing extra when %s', (delivery) => {
    renderTable(user(delivery))

    expect(within(desktopRow()).queryByText(/credentials/i)).toBeNull()
  })

  it('offers Resend when the email failed', async () => {
    const onResendCredentials = vi.fn()
    renderTable(user('not-delivered'), { onResendCredentials })
    const ui = userEvent.setup()

    await ui.click(within(desktopRow()).getByRole('button', { name: 'Actions for sita' }))
    // jsdom has no popover support, so the menu counts as hidden
    await ui.click(
      within(desktopRow()).getByRole('menuitem', { name: 'Resend credentials', hidden: true }),
    )

    expect(onResendCredentials).toHaveBeenCalledWith(expect.objectContaining({ id: 'u1' }))
  })

  it('does not offer Resend otherwise', async () => {
    renderTable(user('delivered'), { onResendCredentials: vi.fn(), onEdit: vi.fn() })
    const ui = userEvent.setup()

    await ui.click(within(desktopRow()).getByRole('button', { name: 'Actions for sita' }))

    expect(
      within(desktopRow()).getByRole('menuitem', { name: 'Edit details', hidden: true }),
    ).toBeInTheDocument()
    expect(
      within(desktopRow()).queryByRole('menuitem', { name: 'Resend credentials', hidden: true }),
    ).toBeNull()
  })
})
