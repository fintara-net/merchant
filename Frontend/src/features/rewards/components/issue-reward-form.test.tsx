import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { RewardIssuance, RewardProduct } from '../schemas'
import { IssueRewardForm } from './issue-reward-form'

const PRODUCTS: RewardProduct[] = [
  { code: 'TOPUP-100', name: 'Khalti top-up Rs 100', requiresMobileNumber: true },
  { code: 'VOUCHER-A', name: 'Foodmandu voucher', requiresMobileNumber: false },
]

const issued = (over: Partial<RewardIssuance> = {}): RewardIssuance => ({
  id: 'iss-1',
  bankId: 'bank-a',
  bankName: 'Bank A',
  productCode: 'TOPUP-100',
  productName: 'Khalti top-up Rs 100',
  status: 'succeeded',
  mobileNumber: '******4567',
  customerReference: null,
  voucherCode: null,
  voucherExpiresAt: null,
  amount: 100,
  failureReason: null,
  warning: null,
  engineRequestId: 'r-1',
  engineTransactionId: 'tx-1',
  issuedBy: 'Alice A',
  createdAt: '2026-11-29T10:00:00Z',
  completedAt: '2026-11-29T10:00:01Z',
  ...over,
})

const fetchMock = vi.fn<typeof fetch>()
const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
const sentBodies = () =>
  fetchMock.mock.calls.map(([, init]) => JSON.parse(String(init?.body)) as Record<string, unknown>)

beforeEach(() => {
  fetchMock.mockReset()
  vi.stubGlobal('fetch', fetchMock)
})
afterEach(() => vi.unstubAllGlobals())

function setup() {
  const onIssued = vi.fn()
  const client = new QueryClient({ defaultOptions: { mutations: { retry: false } } })
  render(
    <QueryClientProvider client={client}>
      <IssueRewardForm products={PRODUCTS} onIssued={onIssued} />
    </QueryClientProvider>,
  )
  return { user: userEvent.setup(), onIssued }
}

async function fillTopup(user: ReturnType<typeof userEvent.setup>) {
  await user.selectOptions(screen.getByLabelText('Reward'), 'TOPUP-100')
  await user.type(screen.getByLabelText("Customer's mobile number"), '9801234567')
}

describe('IssueRewardForm', () => {
  it('asks for a mobile number for a top-up and sends nothing without one', async () => {
    const { user } = setup()
    await user.selectOptions(screen.getByLabelText('Reward'), 'TOPUP-100')
    await user.click(screen.getByRole('button', { name: 'Issue reward' }))

    expect(await screen.findByText("Enter the customer's mobile number")).toBeInTheDocument()
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('does not ask for a mobile number for a voucher', async () => {
    const { user } = setup()
    await user.selectOptions(screen.getByLabelText('Reward'), 'VOUCHER-A')
    expect(screen.queryByLabelText("Customer's mobile number")).toBeNull()
  })

  it('after a lost answer, pressing again sends the same attempt key so it is not issued twice', async () => {
    const { user, onIssued } = setup()
    fetchMock.mockRejectedValueOnce(new TypeError('Failed to fetch'))
    fetchMock.mockResolvedValueOnce(json(200, issued()))

    await fillTopup(user)
    await user.click(screen.getByRole('button', { name: 'Issue reward' }))
    expect(await screen.findByText(/it won't be issued twice/)).toBeInTheDocument()
    // Nothing is reported as issued before the server has answered
    expect(onIssued).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Issue reward' }))
    await waitFor(() => expect(onIssued).toHaveBeenCalledTimes(1))

    const [first, second] = sentBodies()
    expect(first?.idempotencyKey).toBeTruthy()
    expect(second?.idempotencyKey).toBe(first?.idempotencyKey)
    expect(second).toMatchObject({ productCode: 'TOPUP-100', mobileNumber: '9801234567' })
  })

  it('after a definite answer, the next reward gets a new key', async () => {
    const { user, onIssued } = setup()
    fetchMock.mockResolvedValueOnce(json(200, issued()))
    fetchMock.mockResolvedValueOnce(json(200, issued({ id: 'iss-2' })))

    await fillTopup(user)
    await user.click(screen.getByRole('button', { name: 'Issue reward' }))
    await waitFor(() => expect(onIssued).toHaveBeenCalledTimes(1))

    await user.type(screen.getByLabelText("Customer's mobile number"), '9801234567')
    await user.click(screen.getByRole('button', { name: 'Issue reward' }))
    await waitFor(() => expect(onIssued).toHaveBeenCalledTimes(2))

    const [first, second] = sentBodies()
    expect(second?.idempotencyKey).not.toBe(first?.idempotencyKey)
  })

  it('passes a failed result on as failed, not as issued', async () => {
    const { user, onIssued } = setup()
    fetchMock.mockResolvedValueOnce(
      json(200, issued({ status: 'failed', failureReason: 'product pool exhausted' })),
    )

    await fillTopup(user)
    await user.click(screen.getByRole('button', { name: 'Issue reward' }))

    await waitFor(() => expect(onIssued).toHaveBeenCalledTimes(1))
    expect(onIssued.mock.calls[0]?.[0]).toMatchObject({ status: 'failed' })
  })

  it('shows why issuing is unavailable', async () => {
    const { user } = setup()
    fetchMock.mockResolvedValueOnce(
      json(503, {
        message: 'Reward issuing is turned off for your bank.',
        code: 'rewards_unavailable',
      }),
    )

    await fillTopup(user)
    await user.click(screen.getByRole('button', { name: 'Issue reward' }))

    expect(
      await screen.findByText('Reward issuing is turned off for your bank.'),
    ).toBeInTheDocument()
  })
})
