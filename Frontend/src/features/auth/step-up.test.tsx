import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import type * as apiClient from '@/lib/api-client'
import { ApiError, type StepUpHandler } from '@/lib/api-client'
import { StepUpProvider } from './step-up'
import type * as twoFactor from './two-factor'
import { twoFactorKeys } from './two-factor'

const mocks = vi.hoisted(() => ({
  handler: null as StepUpHandler | null,
  verify: vi.fn(),
  confirm: vi.fn(),
}))

vi.mock('@/lib/api-client', async (importOriginal) => ({
  ...(await importOriginal<typeof apiClient>()),
  setStepUpHandler: (h: StepUpHandler | null) => {
    mocks.handler = h
  },
}))
vi.mock('./two-factor', async (importOriginal) => ({
  ...(await importOriginal<typeof twoFactor>()),
  verifyTwoFactor: mocks.verify,
  confirmTwoFactor: mocks.confirm,
}))

// jsdom's <dialog> has no showModal/close
HTMLDialogElement.prototype.showModal ??= function showModal(this: HTMLDialogElement) {
  this.open = true
}
HTMLDialogElement.prototype.close ??= function close(this: HTMLDialogElement) {
  this.open = false
}

function renderProvider(enabled = true, onSignedOut = vi.fn()) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  client.setQueryData(twoFactorKeys.setup, {
    secret: 'JBSWY3DPEHPK3PXP',
    otpAuthUri: 'otpauth://totp/OneBNPL:sita?secret=JBSWY3DPEHPK3PXP',
    issuer: 'OneBNPL Plus',
    accountName: 'sita',
  })
  render(
    <QueryClientProvider client={client}>
      <StepUpProvider enabled={enabled} accountName="sita" onSignedOut={onSignedOut}>
        <p>page</p>
      </StepUpProvider>
    </QueryClientProvider>,
  )
  return { onSignedOut }
}

/** What the API client does on 403 TWO_FACTOR_REQUIRED */
function ask(enrolled: boolean) {
  let answer!: Promise<boolean>
  act(() => {
    answer = mocks.handler!({ enrolled })
  })
  return answer
}

beforeEach(() => {
  mocks.handler = null
  mocks.verify.mockReset()
  mocks.confirm.mockReset()
})

describe('StepUpProvider', () => {
  it('registers nothing while 2FA is switched off', () => {
    renderProvider(false)

    expect(mocks.handler).toBeNull()
  })

  it('asks an enrolled user for a code, verifies it and lets the change go ahead', async () => {
    renderProvider()
    const answer = ask(true)
    const ui = userEvent.setup()

    await ui.type(await screen.findByLabelText('Code'), '123 456')
    await ui.click(screen.getByRole('button', { name: 'Verify' }))

    await expect(answer).resolves.toBe(true)
    expect(mocks.verify).toHaveBeenCalledWith({ code: '123456' })
  })

  it('accepts a recovery code instead', async () => {
    renderProvider()
    const answer = ask(true)
    const ui = userEvent.setup()

    await ui.click(await screen.findByRole('button', { name: 'Use a recovery code instead' }))
    await ui.type(screen.getByLabelText('Recovery code'), 'abcd-efgh')
    await ui.click(screen.getByRole('button', { name: 'Verify' }))

    await expect(answer).resolves.toBe(true)
    expect(mocks.verify).toHaveBeenCalledWith({ recoveryCode: 'abcd-efgh' })
  })

  it('shows a wrong code and keeps asking', async () => {
    mocks.verify.mockRejectedValueOnce(
      new ApiError(400, 'Invalid', { errors: { code: 'That code is wrong.' } }),
    )
    renderProvider()
    ask(true)
    const ui = userEvent.setup()

    await ui.type(await screen.findByLabelText('Code'), '000000')
    await ui.click(screen.getByRole('button', { name: 'Verify' }))

    expect(await screen.findByText('That code is wrong.')).toBeInTheDocument()
    expect(screen.getByLabelText('Code')).toBeInTheDocument()
  })

  it('cancelling refuses the change', async () => {
    renderProvider()
    const answer = ask(true)
    const ui = userEvent.setup()

    await ui.click(await screen.findByRole('button', { name: 'Cancel' }))

    await expect(answer).resolves.toBe(false)
    expect(mocks.verify).not.toHaveBeenCalled()
  })

  it('signs out when the session has ended', async () => {
    mocks.verify.mockRejectedValueOnce(new ApiError(401, 'Signed out'))
    const { onSignedOut } = renderProvider()
    const answer = ask(true)
    const ui = userEvent.setup()

    await ui.type(await screen.findByLabelText('Code'), '123456')
    await ui.click(screen.getByRole('button', { name: 'Verify' }))

    await expect(answer).resolves.toBe(false)
    expect(onSignedOut).toHaveBeenCalled()
  })

  it('walks a user without 2FA through setup, shows the recovery codes, then goes ahead', async () => {
    mocks.confirm.mockResolvedValueOnce(['aaaa-bbbb', 'cccc-dddd'])
    renderProvider()
    const answer = ask(false)
    const ui = userEvent.setup()

    expect(
      await screen.findByRole('heading', { name: 'Set up two-factor authentication' }),
    ).toBeInTheDocument()
    await ui.type(screen.getByLabelText('Code'), '123456')
    await ui.click(screen.getByRole('button', { name: 'Turn on two-factor authentication' }))

    expect(await screen.findByText('aaaa-bbbb')).toBeInTheDocument()
    await ui.click(screen.getByRole('checkbox'))
    await ui.click(screen.getByRole('button', { name: 'Continue' }))

    await expect(answer).resolves.toBe(true)
    expect(mocks.confirm).toHaveBeenCalledWith('123456')
  })
})
