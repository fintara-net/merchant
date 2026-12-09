import { describe, expect, it } from 'vitest'
import { catalogSchema } from './types'

/** As GET /products/catalog answers: a global phone with a photo, and a merchant's own TV */
const phoneRow = {
  id: '6e7add6b-ab76-4cf0-b823-6ebc3fcdb9e9',
  sku: 'IP-16',
  name: 'Apple iPhone 16 (128 GB)',
  brand: 'Apple',
  categorySlug: 'mobiles',
  categoryName: 'Mobile phones',
  mrpPaisa: 18_749_900,
  model: 'A3287',
  specs: ['6.1" Super Retina XDR', 'A18 chip'],
  imageUrl: '/files/products/6e7add6bab764cf0b8236ebc3fcdb9e9/4dcf3479.webp',
  active: true,
  deviceLockEnabled: true,
  ownerMerchantId: null,
  createdAt: '2026-12-03T08:00:45.000Z',
  updatedAt: '2026-12-04T05:02:13.000Z',
}
const tvOwner = '9a8b7c6d-5e4f-4a3b-9c2d-1e0f9a8b7c6d'
const tvRow = {
  id: '0b1f2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d',
  sku: 'P-4F21A9C0',
  name: 'Kingsway TV bundle',
  brand: 'LG',
  categorySlug: 'tv',
  categoryName: 'Televisions',
  mrpPaisa: 5_299_900,
  model: null,
  specs: [],
  imageUrl: null,
  active: false,
  deviceLockEnabled: false,
  ownerMerchantId: tvOwner,
  createdAt: '2026-12-04T06:00:00.000Z',
  updatedAt: '2026-12-04T06:00:00.000Z',
}
const sample = {
  categories: [
    { slug: 'mobiles', name: 'Mobile phones', needsImei: true },
    { slug: 'tv', name: 'Televisions', needsImei: false },
  ],
  products: [phoneRow, tvRow],
}

const without = (product: object, key: string) =>
  Object.fromEntries(Object.entries(product).filter(([k]) => k !== key))

describe('products catalog schema', () => {
  it('reads the catalog as the backend sends it', () => {
    const catalog = catalogSchema.parse(sample)

    expect(catalog.categories).toEqual(sample.categories)
    expect(catalog.products).toMatchObject([
      { deviceLockEnabled: true, ownerMerchantId: null, model: 'A3287' },
      // Missing values come through as undefined, not null
      { deviceLockEnabled: false, ownerMerchantId: tvOwner, model: undefined, imageUrl: undefined },
    ])
  })

  it('treats a missing deviceLockEnabled as off, for an older backend', () => {
    const older = without(phoneRow, 'deviceLockEnabled')
    const catalog = catalogSchema.parse({ ...sample, products: [older] })
    expect(catalog.products).toMatchObject([{ deviceLockEnabled: false }])
  })

  it('refuses a product without an owner field', () => {
    const broken = without(phoneRow, 'ownerMerchantId')
    expect(() => catalogSchema.parse({ ...sample, products: [broken] })).toThrow()
  })
})

describe('brandSchema', () => {
  it('reads GET /brands: a slug and a name', async () => {
    const { brandSchema } = await import('./types')
    expect(brandSchema.array().parse([{ slug: 'apple', name: 'Apple' }])).toEqual([
      { slug: 'apple', name: 'Apple' },
    ])
  })
})
