import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { organisationOptionsQueryOptions, placesQueryOptions } from '@/features/organisations'
import { TransactionFilters, TransactionSearchBar } from './transaction-filters'

function renderFilters(value = {}) {
  const onChange = vi.fn()
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  client.setQueryData(organisationOptionsQueryOptions.queryKey, { banks: [], merchants: [] })
  render(
    <QueryClientProvider client={client}>
      <TransactionSearchBar value={value} onChange={onChange} />
      <TransactionFilters value={value} onChange={onChange} />
    </QueryClientProvider>,
  )
  return onChange
}

describe('transaction filters', () => {
  it('passes a chosen status and payment mode on as they are', async () => {
    const user = userEvent.setup()
    const onChange = renderFilters()

    await user.selectOptions(screen.getByLabelText('Status'), 'failed')
    await user.selectOptions(screen.getByLabelText('Payment mode'), 'qr')

    expect(onChange).toHaveBeenCalledWith({ status: 'failed' })
    expect(onChange).toHaveBeenCalledWith({ mode: 'qr' })
  })

  it('clears a filter when "All" is chosen', async () => {
    const user = userEvent.setup()
    const onChange = renderFilters({ status: 'failed', mode: 'card' })

    await user.selectOptions(screen.getByLabelText('Status'), 'All statuses')
    await user.selectOptions(screen.getByLabelText('Payment mode'), 'All modes')

    expect(onChange).toHaveBeenCalledWith({ status: undefined })
    expect(onChange).toHaveBeenCalledWith({ mode: undefined })
  })

  it('changes what the search box looks in', async () => {
    const user = userEvent.setup()
    const onChange = renderFilters()

    await user.selectOptions(screen.getByLabelText('Search by'), 'rrn')

    expect(onChange).toHaveBeenCalledWith({ searchBy: 'rrn' })
  })

  it('lets a merchant user pick a branch, then one of its outlets', async () => {
    const user = userEvent.setup()
    const onChange = vi.fn()
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
    client.setQueryData(organisationOptionsQueryOptions.queryKey, { banks: [], merchants: [] })
    client.setQueryData(placesQueryOptions().queryKey, {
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
        <TransactionFilters
          value={{ branch: 'b' }}
          onChange={onChange}
          showMerchantFilter={false}
          showPlaceFilter
        />
      </QueryClientProvider>,
    )

    await user.selectOptions(screen.getByLabelText('Branch'), 'Branch A')
    expect(onChange).toHaveBeenCalledWith({ branch: 'a', outlet: undefined })
    // Branch B is chosen: only its outlets
    expect(screen.getByLabelText('Outlet')).toHaveTextContent('Outlet B1')
    expect(screen.getByLabelText('Outlet')).not.toHaveTextContent('Outlet A1')
  })
})
