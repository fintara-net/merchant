import { describe, expect, it, vi } from 'vitest'
import type { z } from 'zod'

const calls: { method: string; path: string; body?: unknown }[] = []
let reply: unknown
vi.mock('@/lib/api-client', () => ({
  ApiError: class extends Error {},
  api: {
    get: (path: string, schema: z.ZodType) => {
      calls.push({ method: 'GET', path })
      return Promise.resolve(schema.parse(reply))
    },
    post: (path: string, schema: z.ZodType, opts?: { body?: unknown }) => {
      calls.push({ method: 'POST', path, body: opts?.body })
      return Promise.resolve(schema.parse(reply))
    },
  },
}))
const { applicationsApi } = await import('./applications-api')
const { applicationQueryOptions } = await import('./api')

/** An application waiting for its QR to be paid, as the server sends it */
const waitingForQr = {
  id: 'a1',
  reference: 'AP-261214-0001',
  stage: 'DOWN_PAYMENT_PENDING',
  closeReason: null,
  closeReasonText: null,
  createdAt: '2026-12-14T09:00:00Z',
  updatedAt: '2026-12-14T09:02:00Z',
  serverTime: '2026-12-14T09:02:00Z',
  eligibilityNo: 'LA-240600',
  store: { id: 's1', code: 'MER-001', name: 'Kingsway Mobiles' },
  outlet: null,
  product: { id: 'p1', name: 'Samsung Galaxy A56', deviceLabel: 'IMEI Number', deviceLockEnabled: false },
  bank: { id: '01a272d9-2bdf', code: 'MOCK_BANK_A', name: 'Mock Bank A', shortName: 'MBA' },
  customer: { accountName: 'Ram Thapa', accountNoMasked: '•••• 1234', mobileMasked: '98XXXXX521' },
  plan: {
    tenure: 6,
    loanPaisa: 5_599_900,
    downPaymentPaisa: 1_400_000,
    emiPaisa: 933_300,
    lastEmiPaisa: 933_400,
    discountPaisa: 0,
    mrpPaisa: 6_999_900,
    financeBps: 8000,
  },
  instalments: [],
  otp: null,
  consent: { text: 'I apply…', givenAt: '2026-12-14T09:01:00Z' },
  offer: {
    loanOfferRef: 'LO-MOCK_BANK_A-261214-0001',
    preApprovalNo: 'PA-261214-0001',
    expiresAt: null,
    decidedAt: '2026-12-14T09:01:00Z',
    eligibleLoanPaisa: null,
    revisedAcceptedAt: null,
  },
  downPayment: {
    mode: 'QR',
    cashPaisa: 0,
    qrPaisa: 1_400_000,
    qrPaidAt: null,
    cashReceiptNo: null,
    cashConfirmedAt: null,
  },
  qr: {
    qrRef: 'PAY7F3A9C2B1D4E',
    payload: '000201010212…6304ABCD',
    purpose: 'DOWN_PAYMENT',
    amountPaisa: 1_400_000,
    status: 'WAITING',
    expiresAt: '2026-12-14T09:07:00Z',
    paidAt: null,
  },
  booking: null,
  device: { imei: '352099012345678', label: 'IMEI Number' },
  deviceWaiver: null,
  settlement: null,
  rules: { minQrPaisa: 100, verifyPaisa: 10_000, qrExpirySec: 300, otpLength: 6 },
}

describe('the bank behind the gateway', () => {
  it('shows the bank’s own QR', async () => {
    reply = waitingForQr

    const app = await applicationsApi.getApplication('a1')

    expect(app.qr?.payload).toBe('000201010212…6304ABCD')
    expect(app.bank).not.toHaveProperty('isMock')
    expect(app).not.toHaveProperty('mockTools')
  })

  it('shows the number the bank texted the code to', async () => {
    reply = {
      ...waitingForQr,
      stage: 'OTP_SENT',
      otp: {
        length: 6,
        sentAt: '2026-12-14T09:00:00Z',
        resendAvailableAt: '2026-12-14T09:00:00Z',
        resendsLeft: 0,
        attemptsLeft: 3,
        expiresAt: '2026-12-14T09:05:00Z',
        sentTo: '98XXXXX4521',
      },
    }

    const app = await applicationsApi.getApplication('a1')

    expect(app.otp?.sentTo).toBe('98XXXXX4521')
  })

  it('“Check payment” asks the server, which asks the bank', async () => {
    reply = { ...waitingForQr, stage: 'BOOKED' }
    calls.length = 0

    await applicationsApi.checkPayment('a1')

    expect(calls).toEqual([
      { method: 'POST', path: '/lending/applications/a1/complete', body: { cashReceiptNo: null } },
    ])
  })

  it('refreshes every 3 seconds only while the QR is waiting', () => {
    const interval = applicationQueryOptions('a1').refetchInterval as (query: {
      state: { data?: { stage: string } }
    }) => number | false

    expect(interval({ state: { data: { stage: 'DOWN_PAYMENT_PENDING' } } })).toBe(3000)
    expect(interval({ state: { data: { stage: 'BANK_REVIEW' } } })).toBe(false)
    expect(interval({ state: { data: { stage: 'OTP_SENT' } } })).toBe(false)
  })
})
