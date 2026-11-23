import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import type { Application } from '../types'
import { ProductDetails, type ImeiState } from './product-details'

const app = {
  product: { id: 'ip-16', name: 'Apple iPhone 16 (128 GB)' },
  bank: { id: 'BANK001', code: 'SIDDNPKA', name: 'Siddhartha Bank' },
  plan: {
    tenure: 9,
    mrpPaisa: 18_749_900,
    downPaymentPaisa: 3_750_000,
    loanPaisa: 14_999_900,
    emiPaisa: 1_666_700,
    lastEmiPaisa: 1_666_300,
    financeBps: 8000,
  },
} as unknown as Application

function Harness() {
  const [imei, setImei] = useState<ImeiState>({ value: '', verified: false })
  return (
    <>
      <ProductDetails app={app} imei={imei} onImeiChange={setImei} />
      <output data-testid="verified">{String(imei.verified)}</output>
    </>
  )
}

describe('ProductDetails', () => {
  it('shows the product and verifies a 15-digit IMEI', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    expect(screen.getByText('Apple iPhone 16 (128 GB)')).toBeInTheDocument()
    expect(screen.getByText('Siddhartha Bank')).toBeInTheDocument()

    const verify = screen.getByRole('button', { name: 'Verify' })
    await user.type(screen.getByLabelText('IMEI number'), '35-20990')
    expect(screen.getByLabelText('IMEI number')).toHaveValue('3520990') // digits only
    expect(verify).toBeDisabled()

    await user.type(screen.getByLabelText('IMEI number'), '12345678')
    expect(verify).toBeEnabled()
    await user.click(verify)
    expect(await screen.findByText('Verified')).toBeInTheDocument()
    expect(screen.getByTestId('verified')).toHaveTextContent('true')
  })

  it('asks for a new check when the IMEI changes after verifying', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    await user.type(screen.getByLabelText('IMEI number'), '352099012345678')
    await user.click(screen.getByRole('button', { name: 'Verify' }))
    await screen.findByText('Verified')

    await user.type(screen.getByLabelText('IMEI number'), '{Backspace}9')
    expect(screen.getByTestId('verified')).toHaveTextContent('false')
    expect(screen.getByRole('button', { name: 'Verify' })).toBeEnabled()
  })
})
