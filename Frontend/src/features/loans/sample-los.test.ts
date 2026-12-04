import { beforeEach, describe, expect, it } from 'vitest'
import { setProductCatalogLoader } from '@/features/products/catalog-cache'
import { hasPendingRevisedOffer, rupeesToPaisa } from './format'
import {
  BANK_DELAY_MS,
  configureSampleLos,
  LosError,
  planFor,
  resetSampleLos,
  sampleLos as los,
  settlementPeriod,
} from './sample-los'
import type { ProductCatalog } from '@/features/products/types'
import type { NewApplication } from './types'
import { bankMismatch, validateCustomer } from './validation'

let now = Date.parse('2026-11-22T06:00:00Z')
const later = (ms: number) => {
  now += ms
}

/** The products catalog the tests sell from, as Products would give it */
const product = (
  id: string,
  name: string,
  brand: string,
  categorySlug: string,
  rupees: number,
) => ({
  id,
  sku: id.toUpperCase(),
  name,
  brand,
  categorySlug,
  categoryName: { mobiles: 'Mobile phones', tv: 'Televisions' }[categorySlug] ?? 'Home appliances',
  mrpPaisa: rupees * 100,
  specs: [],
  active: true,
  deviceLockEnabled: categorySlug === 'mobiles',
  ownerMerchantId: null,
  createdAt: '2026-11-01T00:00:00.000Z',
  updatedAt: '2026-11-01T00:00:00.000Z',
})
const catalog = (): ProductCatalog => ({
  categories: [
    { slug: 'mobiles', name: 'Mobile phones', needsImei: true },
    { slug: 'tv', name: 'Televisions', needsImei: false },
    { slug: 'appliances', name: 'Home appliances', needsImei: false },
  ],
  products: [
    product('sm-a56', 'Samsung Galaxy A56 (8/256)', 'Samsung', 'mobiles', 69_999),
    product('ip-16', 'Apple iPhone 16 (128 GB)', 'Apple', 'mobiles', 187_499),
    product('rm-n14', 'Redmi Note 14 Pro (8/256)', 'Xiaomi', 'mobiles', 44_999),
    product('lg-55uhd', 'LG 55" UHD Smart TV', 'LG', 'tv', 112_499),
    product('sm-43fhd', 'Samsung 43" Full HD Smart TV', 'Samsung', 'tv', 52_999),
    product('wp-265', 'Whirlpool 265 L Refrigerator', 'Whirlpool', 'appliances', 78_124),
    product('dk-15ac', 'Daikin 1.5 Ton Inverter AC', 'Daikin', 'appliances', 118_749),
    product('lg-8wm', 'LG 8 kg Front Load Washer', 'LG', 'appliances', 89_999),
  ],
})

const NEW: NewApplication = {
  productId: 'sm-a56',
  tenure: 6,
  bankId: 'BANK001',
  accountNumber: '00115161234',
  accountName: 'Ram Bahadur Thapa',
  mobile: '9841234521',
}

/** A new application with the code verified and the bank's answer in */
async function approved(input: NewApplication = NEW) {
  const created = await los.createApplication(input)
  const code = created.otp?.demoCode ?? ''
  await los.verifyOtp(created.id, code)
  later(BANK_DELAY_MS)
  return los.getApplication(created.id)
}

beforeEach(() => {
  now = Date.parse('2026-11-22T06:00:00Z')
  configureSampleLos({ now: () => now, delayMs: 0 })
  setProductCatalogLoader(() => Promise.resolve(catalog()))
  resetSampleLos()
})

describe('plans', () => {
  it('finances 80% in whole rupees and adjusts the last installment', () => {
    const plan = planFor(6_999_900, 8000, 12)
    expect(plan.loanPaisa).toBe(5_599_900)
    expect(plan.downPaymentPaisa).toBe(1_400_000)
    expect(plan.emiPaisa).toBe(466_600)
    expect(plan.emiPaisa * 11 + plan.lastEmiPaisa).toBe(plan.loanPaisa)
  })

  it('reads typed rupees as paisa', () => {
    expect(rupeesToPaisa('2500.5')).toBe(250_050)
    expect(rupeesToPaisa('abc')).toBeNaN()
  })
})

describe('checks', () => {
  it('reports each customer field that is wrong', () => {
    const errors = validateCustomer({
      bankId: '',
      accountNumber: '12',
      accountName: 'R',
      mobile: '12',
    })
    expect(Object.keys(errors).sort()).toEqual(['accountName', 'accountNumber', 'bankId', 'mobile'])
    expect(validateCustomer({ ...NEW })).toEqual({})
  })

  it("applies a bank's tenure and amount limits", () => {
    const bank = { name: 'B', tenures: [3, 6], minLoanPaisa: 100_000, maxLoanPaisa: 500_000 }
    expect(bankMismatch(bank, { tenure: 9, loanPaisa: 200_000 })).toMatch(/3, 6 installments/)
    expect(bankMismatch(bank, { tenure: 6, loanPaisa: 50_000 })).toMatch(/from/)
    expect(bankMismatch(bank, { tenure: 6, loanPaisa: 900_000 })).toMatch(/up to/)
    expect(bankMismatch(bank, { tenure: 6, loanPaisa: 200_000 })).toBeNull()
  })

  it('accepts a real bank from the LOS list', async () => {
    const bank = { id: 'BANK001', code: 'SIDDNPKA', name: 'Siddhartha Bank' }
    const app = await los.createApplication({ ...NEW, bankId: bank.id, bank })
    expect(app.bank).toMatchObject({ id: 'BANK001', name: 'Siddhartha Bank', shortName: 'SB' })
    // The demo journey: the code shows on screen and the payment can be simulated
    expect(app.otp?.demoCode).toMatch(/^\d{6}$/)
    expect(app.mockTools).toBe(true)
  })
})

describe('the loan process', () => {
  it('needs the right code, and closes after three wrong ones', async () => {
    const app = await los.createApplication(NEW)
    expect(app.stage).toBe('OTP_SENT')
    expect(app.status).toBe('DRAFT')
    await expect(los.verifyOtp(app.id, '000000')).rejects.toThrow(/2 tries left/)
    await expect(los.verifyOtp(app.id, '000000')).rejects.toThrow(/1 try left/)
    await expect(los.verifyOtp(app.id, '000000')).rejects.toBeInstanceOf(LosError)
    expect((await los.getApplication(app.id)).stage).toBe('CANCELLED')
  })

  it('goes to the bank, then is approved after the bank answers', async () => {
    const created = await los.createApplication(NEW)
    const sent = await los.verifyOtp(created.id, created.otp?.demoCode ?? '')
    expect(sent.stage).toBe('BANK_REVIEW')
    expect(sent.consent.givenAt).not.toBeNull()
    later(BANK_DELAY_MS)
    const app = await los.getApplication(created.id)
    expect(app.stage).toBe('PRE_APPROVED')
    expect(app.offer?.loanOfferRef).toMatch(/^LO-SIDDNPKA-/)
  })

  it('gives the iPhone 16 a partial approval that the store accepts', async () => {
    const app = await approved({ ...NEW, productId: 'ip-16', tenure: 12 })
    expect(app.stage).toBe('PRE_APPROVED')
    expect(app.offer?.eligibleLoanPaisa).toBe(10_000_000)
    expect(hasPendingRevisedOffer(app)).toBe(true)
    expect(app.stageLabel).toBe('Revised offer, waiting for the store')

    const accepted = await los.acceptRevisedOffer(app.id)
    expect(hasPendingRevisedOffer(accepted)).toBe(false)
    expect(accepted.plan.loanPaisa).toBe(10_000_000)
    expect(accepted.plan.downPaymentPaisa).toBe(app.plan.mrpPaisa - 10_000_000)
    expect(accepted.plan.tenure).toBe(12)
    expect(accepted.plan.emiPaisa * 11 + accepted.plan.lastEmiPaisa).toBe(10_000_000)
    await expect(los.acceptRevisedOffer(app.id)).rejects.toThrow(/no revised offer/)
  })

  it('approves other products in full', async () => {
    const app = await approved()
    expect(app.offer?.eligibleLoanPaisa).toBeNull()
    expect(hasPendingRevisedOffer(app)).toBe(false)
  })

  it('rejects an account number ending in 0', async () => {
    const app = await approved({ ...NEW, accountNumber: '00115161230' })
    expect(app.stage).toBe('REJECTED')
    expect(app.status).toBe('REJECTED')
  })

  it('books the loan after a full QR down payment', async () => {
    const app = await approved()
    const qr = await los.chooseDownPayment(app.id, 'QR')
    expect(qr.stage).toBe('DOWN_PAYMENT_PENDING')
    expect(qr.downPayment).toMatchObject({ cashPaisa: 0, qrPaisa: app.plan.downPaymentPaisa })
    await los.simulatePayment(app.id, 'SCANNED')
    const paid = await los.simulatePayment(app.id, 'PAID')
    expect(paid.stage).toBe('BOOKING')
    later(BANK_DELAY_MS)
    const booked = await los.getApplication(app.id)
    expect(booked.stage).toBe('BOOKED')
    expect(booked.status).toBe('APPROVED')
    expect(booked.booking?.loanAccountNo).toBeTruthy()
  })

  it('collects cash after the verification payment', async () => {
    const app = await approved()
    const chosen = await los.chooseDownPayment(app.id, 'CASH')
    expect(chosen.downPayment?.qrPaisa).toBe(10_000) // Rs 100 by QR, the rest in cash
    expect(chosen.downPayment?.cashPaisa).toBe(app.plan.downPaymentPaisa - 10_000)
    const paid = await los.simulatePayment(app.id, 'PAID')
    expect(paid.stage).toBe('CASH_PENDING')
    await expect(los.confirmCash(app.id, ' ')).rejects.toThrow(/receipt/)
    const confirmed = await los.confirmCash(app.id, 'R-1204')
    expect(confirmed.stage).toBe('BOOKING')
    expect(confirmed.downPayment?.cashReceiptNo).toBe('R-1204')
  })

  it('lets a split payment be any amount, with at least Rs 1 by QR, and keeps the IMEI', async () => {
    const app = await approved()
    const dp = app.plan.downPaymentPaisa
    const split = await los.chooseDownPayment(app.id, 'CASH_AND_QR', dp - 100, {
      label: 'IMEI Number',
      value: '352099012345678',
    })
    expect(split.downPayment).toMatchObject({ cashPaisa: dp - 100, qrPaisa: 100 })
    expect(split.device).toEqual({ imei: '352099012345678', label: 'IMEI Number' })
  })

  it('remembers whether the product can be locked, from Products', async () => {
    const phone = await los.createApplication(NEW)
    const tv = await los.createApplication({ ...NEW, productId: 'lg-55uhd' })
    expect(phone.product.deviceLockEnabled).toBe(true)
    expect(tv.product.deviceLockEnabled).toBe(false)
  })

  it('records no device when the store skips it', async () => {
    const app = await approved()
    const chosen = await los.chooseDownPayment(app.id, 'QR', undefined, null)
    expect(chosen.device).toBeNull()
  })

  it("keeps the store's agreement when it sells without the IMEI, and lists those loans", async () => {
    const app = await approved()
    const waiver = {
      agreedAt: '2026-12-04T06:00:00.000Z',
      agreedBy: 'Sita (sita)',
      text: 'I agree…',
    }
    const chosen = await los.chooseDownPayment(app.id, 'QR', undefined, null, waiver)
    expect(chosen.device).toBeNull()
    expect(chosen.deviceWaiver).toEqual(waiver)

    const without = await los.listApplications({ withoutImei: true })
    expect(without.items.map((i) => i.id)).toContain(app.id)
    expect(without.items.every((i) => i.soldWithoutImei)).toBe(true)
  })

  it('gives each stage its number: application, eligibility, pre-approval, invoice', async () => {
    const created = await los.createApplication(NEW)
    expect(created.reference).toMatch(/^AP-\d{6}-\d{4}$/)
    expect(created.eligibilityNo).toBeNull()
    expect(created.status).toBe('DRAFT')

    const verified = await los.verifyOtp(created.id, created.otp?.demoCode ?? '')
    expect(verified.eligibilityNo).toMatch(/^LA-\d+$/)
    later(BANK_DELAY_MS)
    const pre = await los.getApplication(created.id)
    expect(pre.status).toBe('PRE_APPROVED')
    expect(pre.offer?.preApprovalNo).toMatch(/^PA-\d{6}-\d{4}$/)

    await los.chooseDownPayment(created.id, 'QR')
    await los.simulatePayment(created.id, 'PAID')
    later(BANK_DELAY_MS)
    const booked = await los.getApplication(created.id)
    expect(booked.status).toBe('APPROVED')
    expect(booked.booking?.deliveryInvoiceNo).toMatch(/^DOI-\d{6}-\d{4}$/)
  })

  it('works the plan out on the price after a discount', async () => {
    const app = await los.createApplication({ ...NEW, discountPaisa: 1_000_000 })
    const price = app.plan.mrpPaisa - 1_000_000
    expect(app.plan.discountPaisa).toBe(1_000_000)
    expect(app.plan.loanPaisa + app.plan.downPaymentPaisa).toBe(price)
    await expect(
      los.createApplication({ ...NEW, discountPaisa: app.plan.mrpPaisa }),
    ).rejects.toThrow(/less than the MRP/)
  })

  it('limits the cash part of a split payment', async () => {
    const app = await approved()
    const max = app.plan.downPaymentPaisa - app.rules.minQrPaisa
    await expect(los.chooseDownPayment(app.id, 'CASH_AND_QR', max + 100)).rejects.toThrow(
      /at least Rs\. 1\.00/,
    )
    const split = await los.chooseDownPayment(app.id, 'CASH_AND_QR', 500_000)
    expect(split.downPayment).toMatchObject({ cashPaisa: 500_000 })
  })

  it('refuses a payment from another account and lets the store make a new QR', async () => {
    const app = await approved()
    await los.chooseDownPayment(app.id, 'QR')
    const refused = await los.simulatePayment(app.id, 'PAID_OTHER_ACCOUNT')
    expect(refused.qr?.status).toBe('FAILED')
    expect(refused.qr?.failureText).toMatch(/refunded/)
    const fresh = await los.newQr(app.id)
    expect(fresh.qr?.status).toBe('WAITING')
  })

  it('expires an unpaid QR after five minutes', async () => {
    const app = await approved()
    await los.chooseDownPayment(app.id, 'QR')
    later(5 * 60 * 1000)
    expect((await los.getApplication(app.id)).qr?.status).toBe('EXPIRED')
    await expect(los.simulatePayment(app.id, 'PAID')).rejects.toThrow(/can’t be paid/)
  })

  it('can be cancelled while in progress, but not once booked', async () => {
    const app = await approved()
    const cancelled = await los.cancel(app.id)
    expect(cancelled.stage).toBe('CANCELLED')
    await expect(los.cancel(app.id)).rejects.toThrow(/moved on/)
  })
})

describe('reports', () => {
  it('lists newest first, with search, status and pages', async () => {
    const all = await los.listApplications({ pageSize: 5 })
    // 14 seeded: not eligible, cancelled (3) and settled (5) applications aren't listed
    expect(all.total).toBe(6)
    expect(all.counts).toEqual({ ALL: 6, DRAFT: 1, PRE_APPROVED: 2, APPROVED: 3 })
    expect(all.items.some((i) => i.status === 'SETTLED')).toBe(false)
    expect(all.items).toHaveLength(5)
    const times = all.items.map((i) => i.createdAt)
    expect([...times].sort().reverse()).toEqual(times)

    const page2 = await los.listApplications({ pageSize: 4, page: 2 })
    expect(page2.items).toHaveLength(2)

    const drafts = await los.listApplications({ status: 'DRAFT' })
    // Waiting for the customer's code
    expect(drafts.total).toBe(1)
    expect(drafts.items[0]?.ref).toEqual({
      label: 'Application No.',
      value: drafts.items[0]?.reference,
    })

    const pre = await los.listApplications({ status: 'PRE_APPROVED' })
    expect(pre.items.every((i) => i.ref.label === 'Pre-Approval No.')).toBe(true)
    const approvedRows = await los.listApplications({ status: 'APPROVED' })
    expect(approvedRows.items.every((i) => i.ref.label === 'DOI No.')).toBe(true)

    const found = await los.listApplications({ q: 'anita' })
    expect(found.items.map((i) => i.accountName)).toEqual(['Anita Gurung'])
    // Any stage's number finds the application
    const byInvoice = await los.listApplications({
      q: approvedRows.items[0]?.deliveryInvoiceNo ?? '',
    })
    expect(byInvoice.total).toBe(1)
  })

  it('filters by category, brand, product, number of EMIs and bank', async () => {
    const tvs = await los.listApplications({ category: 'tv' })
    expect(tvs.total).toBeGreaterThan(0)
    expect(tvs.items.every((i) => i.categoryName === 'Televisions')).toBe(true)
    const lg = await los.listApplications({ brand: 'LG' })
    expect(lg.items.every((i) => i.brand === 'LG')).toBe(true)
    const product = await los.listApplications({ productId: 'wp-265' })
    expect(product.items.every((i) => i.productId === 'wp-265')).toBe(true)
    const twelve = await los.listApplications({ tenure: 12 })
    expect(twelve.items.every((i) => i.tenure === 12)).toBe(true)
    const bank = await los.listApplications({ bankId: 'BANK001' })
    expect(bank.items.every((i) => i.bank.code === 'SIDDNPKA')).toBe(true)
    // The status counts follow the other filters
    expect(twelve.counts.ALL).toBe(twelve.total)
  })

  it('lists only approved loans as settlements, by period and bank', async () => {
    const month = await los.listSettlements({ range: '30d' })
    // 8 seeded applications are booked within the last 30 days
    expect(month.total).toBe(8)
    expect(month.items.every((s) => s.stage === 'BOOKED')).toBe(true)
    expect(month.totalLoanPaisa).toBe(month.items.reduce((sum, s) => sum + s.loanPaisa, 0))
    // Settlement: loan + QR down payment − 10% service fee − 13% VAT on the fee
    for (const s of month.items) {
      expect(s.serviceFeePaisa).toBe(Math.round(s.loanPaisa * 0.1))
      expect(s.vatPaisa).toBe(Math.round(s.serviceFeePaisa * 0.13))
      expect(s.settlementPaisa).toBe(s.loanPaisa + s.qrPaisa - s.serviceFeePaisa - s.vatPaisa)
    }
    expect(month.totalSettlementPaisa).toBe(
      month.items.reduce((sum, s) => sum + s.settlementPaisa, 0),
    )
    const times = month.items.map((s) => s.approvedAt)
    expect([...times].sort().reverse()).toEqual(times)

    const week = await los.listSettlements({ range: '7d' })
    expect(week.total).toBeLessThan(month.total)
    expect(
      week.items.every((s) => Date.parse(s.approvedAt) >= settlementPeriod('7d', now)[0]),
    ).toBe(true)

    const sid = await los.listSettlements({ range: '30d', bank: 'SIDDNPKA' })
    expect(sid.total).toBeGreaterThan(0)
    expect(sid.items.every((s) => s.bank.code === 'SIDDNPKA')).toBe(true)

    const paged = await los.listSettlements({ range: '30d', pageSize: 3, page: 3 })
    expect(paged.items).toHaveLength(2)
    expect(paged.total).toBe(8)

    const fortnight = await los.listSettlements({ range: '15d' })
    expect(fortnight.total).toBeGreaterThan(week.total)
    expect(fortnight.total).toBeLessThan(month.total)

    // The last few days' loans wait for their VAT bill; older ones are settled
    const toSettle = await los.listSettlements({ range: '30d', state: 'PENDING' })
    const settled = await los.listSettlements({ range: '30d', state: 'SETTLED' })
    expect(toSettle.total).toBe(3)
    expect(settled.total).toBe(5)
    expect(settled.items.every((s) => s.settledAt && s.billFileName && s.doiFileName)).toBe(true)
    expect(settled.items.every((s) => s.status === 'SETTLED')).toBe(true)
    expect(toSettle.items.every((s) => s.status === 'APPROVED')).toBe(true)

    const booked = await los.getApplication(toSettle.items[0]?.id ?? '')
    expect(booked.device?.imei).toMatch(/^35\d{13}$/)
  })

  it('settles a booked loan once, with the signed invoice and the VAT bill', async () => {
    const [pending] = (await los.listSettlements({ range: '30d', state: 'PENDING' })).items
    if (!pending) throw new Error('no loan to settle')
    const files = { doiFileName: 'doi-001.pdf', billFileName: 'bill-001.pdf' }
    await expect(los.settle(pending.id, { ...files, doiFileName: ' ' })).rejects.toThrow(
      /delivery order invoice/,
    )
    await expect(los.settle(pending.id, { ...files, billFileName: ' ' })).rejects.toThrow(
      /VAT bill/,
    )
    const app = await los.settle(pending.id, files)
    expect(app.settlement).toMatchObject(files)
    expect(app.status).toBe('SETTLED')
    await expect(los.settle(pending.id, files)).rejects.toThrow(/already settled/)
    const settled = await los.listSettlements({ range: '30d', state: 'SETTLED' })
    expect(settled.items.some((s) => s.id === pending.id)).toBe(true)

    const draft = await los.createApplication(NEW)
    await expect(los.settle(draft.id, files)).rejects.toThrow(/moved on/)
  })

  it('adds up EMI sales for each period', async () => {
    const sales = await los.emiSales(['today', '7d', '30d'])
    expect(sales.map((s) => s.range)).toEqual(['today', '7d', '30d'])
    const month = await los.listSettlements({ range: '30d' })
    expect(sales[2]?.count).toBe(month.total)
    expect(sales[0]?.count ?? 0).toBeLessThanOrEqual(sales[1]?.count ?? 0)
  })

  it('adds a loan to the settlements once it is booked', async () => {
    const before = await los.listSettlements({ range: 'today' })
    const app = await approved()
    expect((await los.listSettlements({ range: 'today' })).total).toBe(before.total)
    await los.chooseDownPayment(app.id, 'QR')
    await los.simulatePayment(app.id, 'PAID')
    later(BANK_DELAY_MS + 1000)
    const after = await los.listSettlements({ range: 'today' })
    expect(after.total).toBe(before.total + 1)
    expect(after.items[0]?.id).toBe(app.id)
  })

  it('counts settlement periods in Nepal days', () => {
    // 2026-11-22 06:00 UTC is 11:45 in Nepal; the Nepal day began at 2026-11-21 18:15 UTC
    const midnight = Date.parse('2026-11-21T18:15:00Z')
    expect(settlementPeriod('today', now)[0]).toBe(midnight)
    expect(settlementPeriod('yesterday', now)).toEqual([midnight - 86_400_000, midnight])
    expect(settlementPeriod('month', now)[0]).toBe(Date.parse('2026-10-31T18:15:00Z'))
  })

  it('counts a new application on the dashboard', async () => {
    const before = await los.summary()
    await los.createApplication(NEW)
    const after = await los.summary()
    expect(after.today.started).toBe(before.today.started + 1)
    expect(after.today.inProgress).toBe(before.today.inProgress + 1)
    expect(after.recent[0]?.accountName).toBe('Ram Bahadur Thapa')
  })
})
