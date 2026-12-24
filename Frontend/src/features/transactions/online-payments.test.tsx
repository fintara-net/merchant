import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { organisationOptionsQueryOptions } from '@/features/organisations'
import { overviewSchema } from '@/features/overview/api'
import {
  OnlinePaymentsNotice,
  TransactionDetails,
  TransactionFilters,
  TransactionReceipt,
  TransactionSearchBar,
  transactionPageSchema,
  transactionSearchSchema,
  transactionsQueryOptions,
  TransactionsTable,
  type Transaction,
  type TransactionSearch,
} from '.'

// jsdom's <dialog> has no showModal/close
HTMLDialogElement.prototype.showModal ??= function showModal(this: HTMLDialogElement) {
  this.open = true
}
HTMLDialogElement.prototype.close ??= function close(this: HTMLDialogElement) {
  this.open = false
}

/** An online payment as the API sends it */
const online = {
  id: 'gateway-7',
  storeName: 'Himal Traders',
  storeAddress: '',
  terminalId: '',
  rrn: 'RRN-1',
  bankName: 'Test Bank',
  cardNumber: '',
  approvalCode: '',
  createdAt: '2026-11-18T19:50:00Z',
  amount: 100050,
  currency: 'NPR',
  tenureMonths: 12,
  paymentMode: 'online',
  status: 'pending',
  outletId: null,
  outletName: null,
  branchId: null,
  branchName: null,
  orderId: 'ORD-1',
  gatewayTransactionId: 'GTX-1',
}
const page = (items: object[], extra = {}) =>
  transactionPageSchema.parse({ items, page: 1, pageSize: 10, total: items.length, ...extra })
const parsed = (changes = {}): Transaction => page([{ ...online, ...changes }]).items[0]!

const renderFilters = (value: TransactionSearch, showOnline?: boolean) => {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  client.setQueryData(organisationOptionsQueryOptions.queryKey, { banks: [], merchants: [] })
  render(
    <QueryClientProvider client={client}>
      <TransactionSearchBar value={value} onChange={vi.fn()} showOnline={showOnline} />
      <TransactionFilters value={value} onChange={vi.fn()} showOnline={showOnline} />
    </QueryClientProvider>,
  )
}
const modeOptions = () =>
  within(screen.getByLabelText('Payment mode'))
    .getAllByRole('option')
    .map((o) => o.textContent)

describe('online payments: what the API sends', () => {
  it('reads the mode, the references and whether they could be loaded', () => {
    const result = page([online], { onlinePayments: 'unavailable' })
    expect(result.onlinePayments).toBe('unavailable')
    expect(result.items[0]).toMatchObject({ paymentMode: 'online', orderId: 'ORD-1' })
  })

  it('treats a server that knows nothing about them as off', () => {
    const result = page([
      { ...online, paymentMode: 'card', orderId: undefined, gatewayTransactionId: undefined },
    ])
    expect(result.onlinePayments).toBe('off')
    expect(result.items[0]).toMatchObject({ orderId: null, gatewayTransactionId: null })
  })

  it('keeps the online filter in the address', () => {
    expect(transactionSearchSchema.parse({ mode: 'online' })).toEqual({ mode: 'online' })
  })

  it('still accepts an overview with card and QR only', () => {
    const amount = { count: 0, amount: 0 }
    const statuses = ['success', 'failed', 'pending', 'voided', 'reversed', 'refunded']
    const overview = overviewSchema.safeParse({
      range: '7d',
      bucket: 'day',
      currency: 'NPR',
      successful: amount,
      statuses: Object.fromEntries(statuses.map((s) => [s, amount])),
      modes: { card: amount, qr: amount },
      series: [],
      topOutlets: [],
    })
    expect(overview.success).toBe(true)
  })

  it('reads an open list again every 15 seconds', () => {
    expect(transactionsQueryOptions({}).refetchInterval).toBe(15_000)
  })
})

describe('online payments: filters', () => {
  it('are offered only when the server reads them', () => {
    renderFilters({})
    expect(modeOptions()).toEqual(['All modes', 'Card', 'QR'])
  })

  it('can be chosen, and searched by order ID', () => {
    renderFilters({ searchBy: 'rrn' }, true)
    expect(modeOptions()).toEqual(['All modes', 'Card', 'QR', 'Online'])
    expect(screen.getByPlaceholderText('Enter RRN or order ID')).toBeInTheDocument()
  })

  it('stay visible when already chosen, so they can be cleared', () => {
    renderFilters({ mode: 'online' })
    expect(screen.getByLabelText('Payment mode')).toHaveValue('online')
  })
})

describe('online payments: on screen', () => {
  const table = (t: Transaction) =>
    render(
      <TransactionsTable transactions={[t]} onOpen={vi.fn()} onReceipt={vi.fn()} empty={null} />,
    )

  it('show their mode, bank, EMI months and order in the table', () => {
    table(parsed())
    const row = within(screen.getByRole('table')).getAllByRole('row')[1]!
    for (const text of ['RRN-1', 'Order ORD-1', 'Test Bank', '12 Months', 'Online', 'Pending'])
      expect(within(row).getByText(text)).toBeInTheDocument()
  })

  it('show an order ID that stands in for the RRN once', () => {
    table(parsed({ rrn: 'ORD-1' }))
    const row = within(screen.getByRole('table')).getAllByRole('row')[1]!
    expect(within(row).getAllByText(/ORD-1/)).toHaveLength(1)
  })

  it('show every reference in the details and on the receipt', () => {
    const details = render(
      <TransactionDetails transaction={parsed()} onClose={vi.fn()} onReceipt={vi.fn()} />,
    )
    for (const text of ['RRN-1', 'ORD-1', 'GTX-1', 'Online', '12 Months'])
      expect(screen.getByText(text)).toBeInTheDocument()
    details.unmount()

    render(<TransactionReceipt transaction={parsed()} onClose={vi.fn()} />)
    for (const text of ['RRN-1', 'ORD-1', 'GTX-1', 'Online', '12 Months'])
      expect(screen.getByText(text)).toBeInTheDocument()
  })

  it('never call an order ID an RRN', () => {
    render(
      <TransactionDetails
        transaction={parsed({ rrn: 'ORD-1' })}
        onClose={vi.fn()}
        onReceipt={vi.fn()}
      />,
    )
    expect(screen.queryByText('RRN / reference')).not.toBeInTheDocument()
    expect(screen.getByText('Order ID')).toBeInTheDocument()
  })

  it('say so when they are missing from the list', () => {
    render(<OnlinePaymentsNotice />)
    expect(screen.getByRole('status')).toHaveTextContent('Online payments are unavailable')
  })
})
