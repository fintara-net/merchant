import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import { rewardIntegrationBody } from '../api'
import type { RewardIntegration, RewardIntegrationFormValues } from '../schemas'
import { RewardIntegrationForm } from './reward-integration-form'

const SECRET = '0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef'

const notConfigured: RewardIntegration = {
  bankId: 'bank-c',
  bankName: 'Bank C',
  configured: false,
  engineClientId: null,
  secretReference: null,
  secretAvailable: false,
  secretSource: null,
  secretUpdatedAt: null,
  secretStorageReady: true,
  isActive: false,
  products: [],
}

const configured: RewardIntegration = {
  ...notConfigured,
  configured: true,
  engineClientId: 'bank-c-client',
  secretReference: 'rs-0f1e2d3c',
  secretAvailable: true,
  secretSource: 'stored',
  secretUpdatedAt: '2026-11-30T10:00:00Z',
  isActive: true,
  products: [{ code: 'TOPUP-C', name: 'Top-up C', requiresMobileNumber: true, isActive: true }],
}

function setup(integration: RewardIntegration, result?: Awaited<ReturnType<Submit>>) {
  const onSubmit = vi.fn<Submit>().mockResolvedValue(result)
  render(<RewardIntegrationForm integration={integration} onSubmit={onSubmit} onCancel={vi.fn()} />)
  return { user: userEvent.setup(), onSubmit }
}
type Submit = (
  values: RewardIntegrationFormValues,
) => Promise<{ fields: Record<string, string>; root?: string } | void>

describe('RewardIntegrationForm', () => {
  it('asks for the secret on a first set-up and sends it once', async () => {
    const { user, onSubmit } = setup(notConfigured)

    await user.type(screen.getByLabelText('Engine client ID'), 'bank-c-client')
    await user.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByText('Enter the engine secret')).toBeInTheDocument()
    expect(onSubmit).not.toHaveBeenCalled()

    const secret = screen.getByLabelText('Engine secret')
    expect(secret).toHaveAttribute('type', 'password')
    await user.type(secret, SECRET)
    await user.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1))
    expect(rewardIntegrationBody(onSubmit.mock.calls[0]![0])).toMatchObject({
      engineClientId: 'bank-c-client',
      secret: SECRET,
    })
    // Cleared from the form once sent
    await waitFor(() => expect(secret).toHaveValue(''))
  })

  it('shows only whether a secret is configured, and edits keep it without resending', async () => {
    const { user, onSubmit } = setup(configured)

    expect(screen.getByText('Configured.')).toBeInTheDocument()
    expect(screen.queryByLabelText(/engine secret/i)).not.toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1))
    const body = rewardIntegrationBody(onSubmit.mock.calls[0]![0])
    expect(body).not.toHaveProperty('secret')
    expect(body).not.toHaveProperty('replaceSecret')
  })

  it('replaces the secret only when asked to', async () => {
    const { user, onSubmit } = setup(configured)

    await user.click(screen.getByRole('switch', { name: 'Replace the saved secret' }))
    await user.type(screen.getByLabelText('New engine secret'), SECRET)
    await user.click(screen.getByRole('button', { name: 'Save' }))

    await waitFor(() => expect(onSubmit).toHaveBeenCalledTimes(1))
    expect(rewardIntegrationBody(onSubmit.mock.calls[0]![0])).toMatchObject({ secret: SECRET })
  })

  it('refuses a secret pasted as the client ID without repeating it', async () => {
    const { user, onSubmit } = setup(notConfigured)

    await user.type(screen.getByLabelText('Engine client ID'), SECRET)
    await user.type(screen.getByLabelText('Engine secret'), 'another-secret-value-123')
    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByText(/looks like the engine secret/)).toBeInTheDocument()
    expect(onSubmit).not.toHaveBeenCalled()
    expect(document.body.textContent).not.toContain(SECRET)
  })

  it('clears the secret after a failed save and asks for it again', async () => {
    const { user } = setup(notConfigured, { fields: {}, root: 'The secret couldn’t be saved.' })

    await user.type(screen.getByLabelText('Engine client ID'), 'bank-c-client')
    await user.type(screen.getByLabelText('Engine secret'), SECRET)
    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(
      await screen.findByText('Not saved. Paste the secret again to retry.'),
    ).toBeInTheDocument()
    expect(screen.getByLabelText('Engine secret')).toHaveValue('')
  })

  it('says when the server cannot save secrets', () => {
    setup({ ...notConfigured, secretStorageReady: false })

    expect(screen.getByRole('alert')).toHaveTextContent("can't save engine secrets yet")
    expect(screen.getByLabelText('Engine secret')).toBeDisabled()
  })

  it('shows what the engine said each saved reward is, instead of a checkbox', async () => {
    const { user } = setup({
      ...configured,
      products: [
        { code: 'TOPUP-C', name: 'Top-up C', requiresMobileNumber: true, isActive: true },
        { code: 'FOOD-POOL', name: 'Voucher', requiresMobileNumber: false, isActive: true },
      ],
    })

    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
    expect(screen.getByText("Payout to the customer's mobile number")).toBeInTheDocument()
    expect(screen.getByText('Voucher code (no mobile number needed)')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: /Add reward/ }))
    expect(screen.getByText('Checked with the engine when you save')).toBeInTheDocument()
  })

  it('shows engine errors under the reward they belong to', async () => {
    const { user } = setup(configured, {
      fields: {
        'products.0.code':
          "The redemption engine has no reward with this code for this bank's client.",
      },
    })

    await user.click(screen.getByRole('button', { name: 'Save' }))

    expect(await screen.findByText(/has no reward with this code/)).toBeInTheDocument()
    expect(screen.getByLabelText('Engine product code')).toHaveAttribute('aria-invalid', 'true')
  })

  it('reports a missing secret as not configured', () => {
    setup({ ...configured, secretAvailable: false })

    expect(screen.getByText('Not configured.')).toBeInTheDocument()
  })
})
