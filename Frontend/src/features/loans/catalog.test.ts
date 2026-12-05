import { beforeEach, describe, expect, it } from 'vitest'
import { setProductCatalogLoader } from '@/features/products/catalog-cache'
import type { ProductCatalog } from '@/features/products/types'
import { loanCatalog, planFor } from './catalog'
import { rupeesToPaisa } from './format'
import { bankMismatch, validateCustomer } from './validation'

const product = (
  id: string,
  brand: string,
  categorySlug: string,
  rupees: number,
  active = true,
) => ({
  id,
  sku: id.toUpperCase(),
  name: id,
  brand,
  categorySlug,
  categoryName: categorySlug,
  mrpPaisa: rupees * 100,
  specs: [],
  active,
  deviceLockEnabled: categorySlug === 'mobiles',
  ownerMerchantId: null,
  createdAt: '2026-11-01T00:00:00.000Z',
  updatedAt: '2026-11-01T00:00:00.000Z',
})

const catalog = (): ProductCatalog => ({
  categories: [
    { slug: 'mobiles', name: 'Mobile phones', needsImei: true },
    { slug: 'tv', name: 'Televisions', needsImei: false },
  ],
  products: [
    product('sm-a56', 'Samsung', 'mobiles', 69_999),
    product('lg-55uhd', 'LG', 'tv', 112_499),
    product('old-phone', 'Nokia', 'mobiles', 9_999, false),
  ],
})

beforeEach(() => {
  setProductCatalogLoader(() => Promise.resolve(catalog()))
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

describe('catalogue', () => {
  it('sells only active products, with an IMEI for phones and a serial number otherwise', async () => {
    const { products, brands } = await loanCatalog.catalog()
    expect(products.map((p) => [p.id, p.deviceLabel])).toEqual([
      ['sm-a56', 'IMEI Number'],
      ['lg-55uhd', 'Serial Number'],
    ])
    expect(brands).toEqual(['LG', 'Samsung'])
    expect(products[0]?.plans.map((p) => p.tenure)).toEqual([3, 6, 9, 12, 18])
  })

  it('quotes a plan with its schedule, and refuses one it does not offer', async () => {
    const quote = await loanCatalog.quote('sm-a56', 6)
    expect(quote.schedule).toHaveLength(6)
    expect(quote.schedule.reduce((sum, i) => sum + i.amountPaisa, 0)).toBe(quote.plan.loanPaisa)
    await expect(loanCatalog.quote('sm-a56', 7)).rejects.toThrow('This plan isn’t available.')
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
    expect(
      validateCustomer({
        bankId: 'BANK001',
        accountNumber: '00115161234',
        accountName: 'Ram Bahadur Thapa',
        mobile: '9841234521',
      }),
    ).toEqual({})
  })

  it("applies a bank's tenure and amount limits", () => {
    const bank = { name: 'B', tenures: [3, 6], minLoanPaisa: 100_000, maxLoanPaisa: 500_000 }
    expect(bankMismatch(bank, { tenure: 9, loanPaisa: 200_000 })).toMatch(/3, 6 installments/)
    expect(bankMismatch(bank, { tenure: 6, loanPaisa: 50_000 })).toMatch(/from/)
    expect(bankMismatch(bank, { tenure: 6, loanPaisa: 900_000 })).toMatch(/up to/)
    expect(bankMismatch(bank, { tenure: 6, loanPaisa: 200_000 })).toBeNull()
  })
})
