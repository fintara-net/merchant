import { beforeEach, describe, expect, it, vi } from 'vitest'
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

const bank = {
  id: 'BANK001',
  code: 'SIDDNPKA',
  name: 'Siddhartha Bank',
  shortName: 'SB',
}
const item = (settledAt: string | null) => ({
  id: 'a1',
  reference: 'AP-261206-0001',
  createdAt: '2026-12-06T04:00:00Z',
  stage: 'BOOKED',
  revisedOfferPending: false,
  storeName: 'Kingsway Mobiles',
  productName: 'Samsung Galaxy A56',
  bank,
  accountName: 'Ram Thapa',
  mobileMasked: '98XXXXX521',
  soldWithoutImei: false,
  tenure: 6,
  emiPaisa: 933_300,
  loanPaisa: 5_599_900,
  mrpPaisa: 6_999_900,
  loanOfferRef: 'LO-1',
  productId: 'p1',
  categoryName: 'Mobile phones',
  brand: 'Samsung',
  eligibilityNo: 'LA-240600',
  preApprovalNo: 'PA-261206-4170',
  deliveryInvoiceNo: 'DOI-261206-2101',
  settledAt,
})
const settlementRow = (state: 'PENDING' | 'SETTLED') => ({
  loan: item(state === 'SETTLED' ? '2026-12-06T05:00:00Z' : null),
  approvedAt: '2026-12-06T04:30:00Z',
  loanAccountNo: 'SIDDNPKA-LN-1',
  downPaymentPaisa: 1_400_000,
  qrPaisa: 1_400_000,
  serviceFeePaisa: 559_990,
  vatPaisa: 72_799,
  settlementPaisa: 6_367_111,
  settlementState: state,
  doiFileName: state === 'SETTLED' ? 'doi.pdf' : null,
  billFileName: state === 'SETTLED' ? 'bill.png' : null,
})

beforeEach(() => {
  calls.length = 0
})

describe('settlements from the backend', () => {
  it('shows a settled loan as Settled, with its documents', async () => {
    reply = {
      items: [settlementRow('SETTLED'), settlementRow('PENDING')],
      total: 2,
      totalLoanPaisa: 0,
      totalSettlementPaisa: 0,
      page: 1,
      pageSize: 10,
    }
    const list = await applicationsApi.listSettlements({ state: 'SETTLED' })

    expect(calls[0]?.path).toBe('/lending/applications/settlements')
    expect(list.items.map((s) => [s.status, s.settlementState, s.doiFileName])).toEqual([
      ['SETTLED', 'SETTLED', 'doi.pdf'],
      ['APPROVED', 'PENDING', null],
    ])
  })

  it('sends both documents as a form upload', async () => {
    reply = undefined
    const doi = new File(['%PDF-1.7'], 'doi.pdf', { type: 'application/pdf' })
    const bill = new File(['png'], 'bill.png', { type: 'image/png' })

    await applicationsApi.settle('a1', { doi, bill }).catch(() => undefined)

    const sent = calls[0]
    expect(sent?.path).toBe('/lending/applications/a1/settle')
    expect(sent?.body).toBeInstanceOf(FormData)
    const form = sent?.body as FormData
    expect((form.get('doi') as File).name).toBe('doi.pdf')
    expect((form.get('bill') as File).name).toBe('bill.png')
  })
})

describe('VCC sales', () => {
  it('lists a paid VCC sale as paid in full and filters by mode', async () => {
    reply = {
      items: [{ ...item(null), paymentMethod: 'VCC', accountName: '', tenure: 0, loanPaisa: 0 }],
      total: 1,
      counts: { all: 1, draft: 0, preApproved: 0, approved: 1 },
      page: 1,
      pageSize: 20,
    }
    const list = await applicationsApi.listApplications({ method: 'VCC' })

    expect(list.items[0]).toMatchObject({
      paymentMethod: 'VCC',
      stageLabel: 'Booked (Fonepay VCC)',
    })
    expect(calls[0]).toMatchObject({ method: 'GET', path: '/lending/applications' })
  })

  it('reads an older answer without a payment method as a loan', async () => {
    reply = {
      items: [item(null)],
      total: 1,
      counts: { all: 1, draft: 0, preApproved: 0, approved: 1 },
      page: 1,
      pageSize: 20,
    }
    const list = await applicationsApi.listApplications({})

    expect(list.items[0]).toMatchObject({ paymentMethod: 'LOAN', stageLabel: 'Loan booked' })
  })

  it('starts a VCC sale with the product, bank and plan but no account details', async () => {
    reply = undefined
    await applicationsApi
      .startVccSale({
        productId: 'p1',
        tenure: 6,
        bankId: 'b1',
        discountPaisa: 99_900,
        outletId: 'o1',
      })
      .catch(() => undefined)

    expect(calls[0]).toEqual({
      method: 'POST',
      path: '/lending/applications/vcc',
      body: { productId: 'p1', tenure: 6, bankId: 'b1', discountPaisa: 99_900, outletId: 'o1' },
    })
  })
})
