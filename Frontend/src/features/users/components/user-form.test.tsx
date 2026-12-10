import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { organisationOptionsQueryOptions, placesQueryOptions } from '@/features/organisations'
import { merchantRolesQueryOptions } from '../api'
import { UserForm } from './user-form'

const MERCHANT = { id: 'm1', name: 'Kingsway Mobiles' }

function renderForm(
  onSubmit = vi.fn().mockResolvedValue(undefined),
  extra: Partial<Parameters<typeof UserForm>[0]> = {},
) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  client.setQueryData(organisationOptionsQueryOptions.queryKey, {
    banks: [],
    merchants: [MERCHANT],
  })
  client.setQueryData(merchantRolesQueryOptions.queryKey, [
    { code: 'merchant-viewer', name: 'Viewer', description: '' },
    { code: 'merchant-manager', name: 'Manager', description: '' },
  ])
  client.setQueryData(placesQueryOptions(MERCHANT.id).queryKey, {
    level: 'merchant',
    branchId: null,
    outletId: null,
    branches: [
      { id: 'a', name: 'Branch A', outlets: [{ id: 'a1', name: 'Outlet A1' }] },
      { id: 'b', name: 'Branch B', outlets: [{ id: 'b1', name: 'Outlet B1' }] },
    ],
  })
  render(
    <QueryClientProvider client={client}>
      <UserForm
        ownMerchant={MERCHANT}
        submitLabel="Create user"
        onSubmit={onSubmit}
        onCancel={() => {}}
        {...extra}
      />
    </QueryClientProvider>,
  )
  return onSubmit
}

async function fillDetails(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText('First name'), 'Sita')
  await user.type(screen.getByLabelText('Last name'), 'Sharma')
  await user.type(screen.getByLabelText('Username'), 'sita')
  await user.type(screen.getByLabelText('Phone number'), '9800000001')
  await user.type(screen.getByLabelText('Email'), 'sita@example.test')
}

describe('UserForm works at', () => {
  it('asks every merchant user where they work, whatever the role', async () => {
    const user = userEvent.setup()
    renderForm()
    await user.selectOptions(screen.getByLabelText('Role'), 'Viewer')

    expect(screen.getByLabelText('Branch')).toHaveValue('')
    expect(screen.getByLabelText('Branch')).toHaveTextContent('Whole merchant')
    // No outlet to choose until a branch is
    expect(screen.getByLabelText('Outlet')).toBeDisabled()
  })

  it('sends the whole merchant when left empty', async () => {
    const user = userEvent.setup()
    const onSubmit = renderForm()
    await fillDetails(user)
    await user.selectOptions(screen.getByLabelText('Role'), 'Viewer')
    await user.click(screen.getByRole('button', { name: 'Create user' }))

    expect(onSubmit).toHaveBeenCalledWith(
      expect.objectContaining({ roleCode: 'merchant-viewer', branchId: '', outletId: '' }),
    )
  })

  it('offers only the chosen branch’s outlets and sends them', async () => {
    const user = userEvent.setup()
    const onSubmit = renderForm()
    await fillDetails(user)
    await user.selectOptions(screen.getByLabelText('Role'), 'Viewer')
    await user.selectOptions(screen.getByLabelText('Branch'), 'Branch B')

    expect(screen.getByLabelText('Outlet')).toHaveTextContent('Whole branch')
    expect(screen.getByLabelText('Outlet')).not.toHaveTextContent('Outlet A1')
    await user.selectOptions(screen.getByLabelText('Outlet'), 'Outlet B1')
    await user.click(screen.getByRole('button', { name: 'Create user' }))

    expect(onSubmit).toHaveBeenCalledWith(
      expect.objectContaining({ roleCode: 'merchant-viewer', branchId: 'b', outletId: 'b1' }),
    )
  })

  it('drops the outlet when another branch is chosen', async () => {
    const user = userEvent.setup()
    renderForm()
    await user.selectOptions(screen.getByLabelText('Branch'), 'Branch A')
    await user.selectOptions(screen.getByLabelText('Outlet'), 'Outlet A1')
    await user.selectOptions(screen.getByLabelText('Branch'), 'Branch B')

    expect(screen.getByLabelText('Outlet')).toHaveValue('')
  })
})

describe('UserForm email credentials', () => {
  const toggle = () => screen.getByRole('switch', { name: 'Email credentials to user' })

  it('is off by default and sends false', async () => {
    const user = userEvent.setup()
    const onSubmit = renderForm(undefined, { credentialEmailAvailable: true })
    expect(toggle()).not.toBeChecked()
    await fillDetails(user)
    await user.selectOptions(screen.getByLabelText('Role'), 'Viewer')
    await user.click(screen.getByRole('button', { name: 'Create user' }))

    expect(onSubmit).toHaveBeenCalledWith(expect.objectContaining({ emailCredentials: false }))
  })

  it('sends true when switched on', async () => {
    const user = userEvent.setup()
    const onSubmit = renderForm(undefined, { credentialEmailAvailable: true })
    await fillDetails(user)
    await user.selectOptions(screen.getByLabelText('Role'), 'Viewer')
    await user.click(toggle())
    await user.click(screen.getByRole('button', { name: 'Create user' }))

    expect(onSubmit).toHaveBeenCalledWith(expect.objectContaining({ emailCredentials: true }))
  })

  it('is disabled with a reason when email is not set up', () => {
    renderForm(undefined, { credentialEmailAvailable: false })

    expect(toggle()).toBeDisabled()
    expect(toggle()).not.toBeChecked()
    expect(screen.getByText(/Email isn.t set up on this server/)).toBeInTheDocument()
  })

  it('is not offered when editing', () => {
    renderForm(undefined, { isEdit: true, credentialEmailAvailable: true })

    expect(screen.queryByRole('switch', { name: 'Email credentials to user' })).toBeNull()
  })
})
