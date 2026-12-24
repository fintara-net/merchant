import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { authKeys } from '@/features/auth/api'
import type { Application } from '../types'
import { DoneStep } from './done-step'

const sale: Application = {
  id: 'a1',
  reference: 'AP-261220-0001',
  paymentMethod: 'LOAN',
  stage: 'BOOKED',
  stageLabel: 'Loan booked',
  status: 'APPROVED',
  closeReason: null,
  closeReasonText: null,
  bankMessage: null,
  createdAt: '2026-12-20T09:00:00Z',
  updatedAt: '2026-12-20T09:05:00Z',
  serverTime: '2026-12-20T09:05:00Z',
  eligibilityNo: 'LA-240600',
  store: { id: 'm1', code: 'MER00217', name: 'Kingsway Mobiles' },
  product: { id: 'p1', name: 'Galaxy A56', deviceLabel: 'IMEI Number' },
  bank: {
    id: 'b1',
    code: 'MOCK_BANK_A',
    name: 'Fintara Bank',
    shortName: 'FB',
  } as Application['bank'],
  customer: { accountName: 'Ram Thapa', accountNoMasked: '•••• 1234', mobileMasked: '98XXXXX521' },
  plan: {
    tenure: 6,
    loanPaisa: 1_160_000,
    downPaymentPaisa: 290_000,
    emiPaisa: 193_300,
    lastEmiPaisa: 193_500,
    discountPaisa: 50_000,
    mrpPaisa: 1_500_000,
    financeBps: 8000,
  },
  instalments: [],
  otp: null,
  consent: { text: '', givenAt: null },
  offer: null,
  downPayment: null,
  qr: null,
  booking: { loanAccountNo: '1', bookedAt: null, deliveryInvoiceNo: 'DOI-2106' },
  device: null,
  deviceWaiver: null,
  settlement: null,
  rules: { minQrPaisa: 100, verifyPaisa: 10_000, qrExpirySec: 300, otpLength: 6 },
}

function show(app: Application, organisation: object | null = null) {
  const client = new QueryClient()
  client.setQueryData(authKeys.session(), { organisation })
  const noop = () => Promise.resolve(app)
  render(
    <QueryClientProvider client={client}>
      <DoneStep app={app} run={noop} reload={noop} />
    </QueryClientProvider>,
  )
}

/** The value beside a label on the invoice */
const valueOf = (label: string) => screen.getByText(label, { selector: 'dt' }).nextSibling

describe('Delivery Order Invoice', () => {
  it('shows a Fonepay VCC sale with the seller only', () => {
    show({ ...sale, paymentMethod: 'VCC' })

    expect(screen.getByText('Seller Details')).toBeInTheDocument()
    expect(screen.queryByText('Buyer Details')).toBeNull()
    expect(valueOf('Merchant ID')).toHaveTextContent('MER00217')
    expect(valueOf('Payment Method')).toHaveTextContent('Fonepay VCC')
    expect(screen.queryByText('TPIN')).toBeNull()
    expect(screen.getByText(/^I hereby agree to the terms/)).toHaveTextContent(
      'purchase by Fonepay VCC arranged through OneBNPL, including 6 EMIs of Rs. 1,933.00 through Fintara Bank.',
    )
    expect(screen.queryByText('Address')).toBeNull()
  })

  it('shows the total after discount and an EMI with no interest', () => {
    show(sale)

    expect(valueOf('Total Price After Discount')).toHaveTextContent('Rs. 14,500.00')
    expect(valueOf('EMI Principal (per Month)')).toHaveTextContent('Rs. 1,933.00')
    expect(valueOf('EMI Interest (0%)')).toHaveTextContent('Rs. 0.00')
    expect(valueOf('Monthly Installment')).toHaveTextContent('Rs. 1,933.00')
    expect(valueOf('Last Installment')).toHaveTextContent('Rs. 1,935.00')
  })

  it('shows a BNPL EMI sale with the seller and the buyer', () => {
    show(sale, { id: 'm1', address: 'New Road', phoneNumber: null })

    expect(valueOf('Payment Method')).toHaveTextContent('BNPL EMI')
    expect(valueOf('Address')).toHaveTextContent('New Road')
    expect(screen.queryByText('Phone')).toBeNull()
    expect(screen.getByText('Buyer Details')).toBeInTheDocument()
    expect(screen.getByText(/hereby agree to the terms/)).toHaveTextContent(
      'I, Ram Thapa, hereby agree to the terms and conditions of the BNPL EMI from Fintara Bank',
    )
    expect(valueOf('Mobile Number')).toHaveTextContent('98XXXXX521')
  })

  it('names a saved PDF after the invoice', () => {
    document.title = 'OneBNPL Plus Dashboard'
    show(sale)
    window.dispatchEvent(new Event('beforeprint'))
    expect(document.title).toBe('DOI-2106')
    window.dispatchEvent(new Event('afterprint'))
    expect(document.title).toBe('OneBNPL Plus Dashboard')
  })
})
