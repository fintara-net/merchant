import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { organisationOptionsQueryOptions } from '@/features/organisations'
import { merchantGroupsQueryOptions, usersQueryOptions } from '../api'
import type { ManagedUser } from '../schemas'
import { MerchantUserGroups } from './merchant-user-groups'

const KINGSWAY = { id: 'm1', name: 'Kingsway Mobiles' }
const HIMAL = { id: 'm2', name: 'Himal Traders' }

const user = (username: string, extra: Partial<ManagedUser> = {}): ManagedUser => ({
  id: username,
  username,
  firstName: 'Test',
  middleName: null,
  lastName: 'User',
  email: `${username}@example.test`,
  phoneNumber: '9800000000',
  userType: 'merchant',
  bankId: null,
  merchantId: KINGSWAY.id,
  status: 'active',
  locked: false,
  isProtected: false,
  twoFactorEnabled: false,
  credentialDelivery: 'not-emailed',
  roleCode: 'merchant-viewer',
  roleName: 'Viewer',
  branchId: null,
  branchName: null,
  outletId: null,
  outletName: null,
  ...extra,
})

function renderGroups(onOpenAll = vi.fn()) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  client.setQueryData(organisationOptionsQueryOptions.queryKey, {
    banks: [],
    merchants: [KINGSWAY, HIMAL],
  })
  client.setQueryData(merchantGroupsQueryOptions.queryKey, [
    {
      merchantId: HIMAL.id,
      name: HIMAL.name,
      code: 'MER002',
      status: 'inactive',
      users: 0,
      active: 0,
    },
    {
      merchantId: KINGSWAY.id,
      name: KINGSWAY.name,
      code: 'MER001',
      status: 'active',
      users: 2,
      active: 1,
    },
  ])
  client.setQueryData(
    usersQueryOptions({ type: 'merchant', merchant: KINGSWAY.id, page: 1, pageSize: 10 }).queryKey,
    {
      items: [
        user('demo-merchant', { roleName: 'Merchant Admin' }),
        user('demo-outlet', {
          roleName: 'Manager',
          branchName: 'Branch A',
          outletName: 'Outlet A1',
          status: 'inactive',
        }),
      ],
      page: 1,
      pageSize: 10,
      total: 2,
      activeCount: 1,
    },
  )
  render(
    <QueryClientProvider client={client}>
      <MerchantUserGroups selected={new Set()} onSelectedChange={vi.fn()} onOpenAll={onOpenAll} />
    </QueryClientProvider>,
  )
  return onOpenAll
}

describe('MerchantUserGroups', () => {
  it('lists each merchant closed, with its user counts', () => {
    renderGroups()

    const kingsway = screen.getByRole('listitem', { name: 'Kingsway Mobiles' })
    expect(kingsway).toHaveTextContent('MER001')
    expect(kingsway).toHaveTextContent('2 users · 1 active')
    expect(screen.getByRole('listitem', { name: 'Himal Traders' })).toHaveTextContent('0 users')
    expect(screen.getByRole('listitem', { name: 'Himal Traders' })).toHaveTextContent('Inactive')
    expect(screen.queryByText('demo-merchant')).not.toBeInTheDocument()
  })

  it('shows a merchant’s users, with role and where they work, when opened', async () => {
    const u = userEvent.setup()
    renderGroups()

    const toggle = screen.getByRole('button', { name: 'Show users of Kingsway Mobiles' })
    await u.click(toggle)

    expect(toggle).toHaveAttribute('aria-expanded', 'true')
    const kingsway = screen.getByRole('listitem', { name: 'Kingsway Mobiles' })
    const table = within(kingsway).getByRole('table')
    expect(within(table).getByText('demo-merchant')).toBeInTheDocument()
    expect(within(table).getByText('Merchant Admin')).toBeInTheDocument()
    expect(within(table).getByText('Branch A · Outlet A1')).toBeInTheDocument()
    expect(within(table).getAllByText('Whole merchant').length).toBeGreaterThan(0)

    // The merchant is already named on the row above: no Organisation column repeating it
    expect(within(table).queryByRole('columnheader', { name: 'Organisation' })).toBeNull()
    expect(within(table).queryByText('Kingsway Mobiles')).toBeNull()

    await u.click(screen.getByRole('button', { name: 'Hide users of Kingsway Mobiles' }))
    expect(screen.queryByText('demo-merchant')).not.toBeInTheDocument()
  })

  it('says so when an opened merchant has no users yet', async () => {
    const u = userEvent.setup()
    renderGroups()

    await u.click(screen.getByRole('button', { name: 'Show users of Himal Traders' }))

    expect(screen.getByRole('listitem', { name: 'Himal Traders' })).toHaveTextContent(
      'No users yet',
    )
  })

  it('opens the full list of one merchant’s users', async () => {
    const u = userEvent.setup()
    const onOpenAll = renderGroups()

    await u.click(screen.getByRole('button', { name: 'Show users of Kingsway Mobiles' }))
    await u.click(screen.getByRole('button', { name: 'Open all users of Kingsway Mobiles' }))

    expect(onOpenAll).toHaveBeenCalledWith(KINGSWAY.id)
  })
})
