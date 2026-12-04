import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { describe, expect, it } from 'vitest'
import { catalogQueryOptions } from '../api'
import type { Application, Catalog } from '../types'
import { ProductDetails, type ImeiState } from './product-details'

const plan = {
  tenure: 9,
  mrpPaisa: 18_749_900,
  downPaymentPaisa: 3_750_000,
  loanPaisa: 14_999_900,
  emiPaisa: 1_666_700,
  lastEmiPaisa: 1_666_300,
  financeBps: 8000,
}
const phone = {
  product: { id: 'ip-16', name: 'Apple iPhone 16 (128 GB)' },
  bank: { id: 'BANK001', code: 'SIDDNPKA', name: 'Siddhartha Bank' },
  store: { id: 'store', code: 'MER00217', name: 'Kingsway Mobiles' },
  plan,
} as unknown as Application
const tv = {
  ...phone,
  product: { id: 'lg-55uhd', name: 'LG 55" UHD Smart TV' },
} as unknown as Application

// Only what the component reads: what each product's category records for a unit
const catalog = {
  products: [
    { id: 'ip-16', deviceLabel: 'IMEI Number' },
    { id: 'lg-55uhd', deviceLabel: 'Serial Number' },
  ],
} as unknown as Catalog

function Harness({ app, skippable = false }: { app: Application; skippable?: boolean }) {
  // As the down payment step starts it: a phone's IMEI is required (on), a serial number off
  const [imei, setImei] = useState<ImeiState>({
    value: '',
    verified: false,
    enabled: app.product.id === 'ip-16',
  })
  return (
    <>
      <ProductDetails
        app={app}
        imei={imei}
        onImeiChange={setImei}
        onSkipImei={
          skippable
            ? () =>
                setImei({
                  value: '',
                  verified: false,
                  enabled: true,
                  label: 'IMEI Number',
                  waived: true,
                })
            : undefined
        }
      />
      <output data-testid="state">
        {JSON.stringify({
          verified: imei.verified,
          enabled: imei.enabled,
          label: imei.label,
          waived: imei.waived ?? false,
        })}
      </output>
    </>
  )
}

function renderWith(app: Application, skippable = false) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  client.setQueryData(catalogQueryOptions.queryKey, catalog)
  return render(
    <QueryClientProvider client={client}>
      <Harness app={app} skippable={skippable} />
    </QueryClientProvider>,
  )
}

const state = () => JSON.parse(screen.getByTestId('state').textContent ?? '{}') as ImeiState

describe('ProductDetails', () => {
  it('asks for the IMEI straight away for a phone: it is required, with no checkbox', () => {
    renderWith(phone)
    expect(screen.getByText('Apple iPhone 16 (128 GB)')).toBeInTheDocument()
    expect(screen.queryByRole('checkbox')).toBeNull()
    expect(screen.getByLabelText('IMEI Number')).toBeInTheDocument()
    expect(screen.getByText(/Required/)).toBeInTheDocument()
  })

  it('verifies a 15-digit IMEI, and lets the store change it afterwards', async () => {
    const user = userEvent.setup()
    renderWith(phone)
    const verify = screen.getByRole('button', { name: 'Verify' })
    await user.type(screen.getByLabelText('IMEI Number'), '35-20990')
    expect(screen.getByLabelText('IMEI Number')).toHaveValue('3520990') // digits only
    expect(verify).toBeDisabled()

    await user.type(screen.getByLabelText('IMEI Number'), '12345678')
    expect(verify).toBeEnabled()
    await user.click(verify)
    expect(await screen.findByText('Verified')).toBeInTheDocument()
    expect(state()).toMatchObject({ verified: true, label: 'IMEI Number' })

    await user.click(screen.getByRole('button', { name: 'Change' }))
    expect(state()).toMatchObject({ verified: false })
    expect(screen.getByRole('button', { name: 'Verify' })).toBeEnabled()
  })

  it('lets the store continue without the IMEI, and go back to entering it', async () => {
    const user = userEvent.setup()
    renderWith(phone, true)

    await user.click(screen.getByRole('button', { name: /Continue without IMEI/ }))
    expect(state()).toMatchObject({ waived: true, verified: false })
    expect(screen.getByText('Selling without the IMEI')).toBeInTheDocument()
    expect(screen.getByText(/Kingsway Mobiles pays Fintara/)).toBeInTheDocument()
    expect(screen.queryByLabelText('IMEI Number')).toBeNull()

    await user.click(screen.getByRole('button', { name: 'Enter the IMEI instead' }))
    expect(state()).toMatchObject({ waived: false })
    expect(screen.getByLabelText('IMEI Number')).toBeInTheDocument()
  })

  it('offers no way round the IMEI unless the page allows it', () => {
    renderWith(phone)
    expect(screen.queryByRole('button', { name: /Continue without IMEI/ })).toBeNull()
  })

  it('keeps a serial number optional: the box shows only once ticked', async () => {
    const user = userEvent.setup()
    renderWith(tv)
    expect(screen.queryByLabelText('Serial Number')).toBeNull()
    const box = screen.getByRole('checkbox', { name: /Enter the Serial Number/ })
    await user.click(box)
    await user.type(screen.getByLabelText('Serial Number'), 'AB123456')
    await user.click(screen.getByRole('button', { name: 'Verify' }))
    await screen.findByText('Verified')

    await user.click(box)
    expect(screen.queryByLabelText('Serial Number')).toBeNull()
    expect(state()).toMatchObject({ enabled: false, verified: false })
  })

  it('asks for a serial number for anything but a phone', async () => {
    const user = userEvent.setup()
    renderWith(tv)
    await user.click(screen.getByRole('checkbox', { name: /Enter the Serial Number/ }))
    const field = screen.getByLabelText('Serial Number')

    await user.type(field, 'ab1')
    expect(field).toHaveValue('AB1')
    await user.click(screen.getByRole('button', { name: 'Verify' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Enter the serial number from the product label.',
    )

    await user.type(field, '23456')
    await user.click(screen.getByRole('button', { name: 'Verify' }))
    expect(await screen.findByText('Verified')).toBeInTheDocument()
    expect(state()).toMatchObject({ verified: true, label: 'Serial Number' })
  })
})
