import type { Category, CategoryInput, Product, ProductCatalog, ProductInput } from './types'

/** Products kept in the browser until the products API exists */

export class ProductError extends Error {
  readonly status: number
  readonly code: string
  readonly fields: Record<string, string>

  constructor(status: number, message: string, code: string, fields: Record<string, string> = {}) {
    super(message)
    this.name = 'ProductError'
    this.status = status
    this.code = code
    this.fields = fields
  }
}

const STORAGE_KEY = 'onebnpl.products.v1'
const SEEDED_AT = '2026-11-01T00:00:00.000Z'

const SEED_CATEGORIES: Category[] = [
  { slug: 'mobiles', name: 'Mobile phones', needsImei: true },
  { slug: 'tv', name: 'Televisions', needsImei: false },
  { slug: 'appliances', name: 'Home appliances', needsImei: false },
]

type Stored = Omit<Product, 'categoryName'>

function seed(
  id: string,
  name: string,
  brand: string,
  categorySlug: string,
  mrpRupees: number,
  model: string,
  specs: string[],
): Stored {
  return {
    id,
    sku: id.toUpperCase(),
    name,
    brand,
    categorySlug,
    mrpPaisa: mrpRupees * 100,
    model,
    specs,
    active: true,
    createdAt: SEEDED_AT,
    updatedAt: SEEDED_AT,
  }
}

const SEED_PRODUCTS: Stored[] = [
  seed('sm-a56', 'Samsung Galaxy A56 (8/256)', 'Samsung', 'mobiles', 69_999, 'SM-A566E', [
    '6.7" Super AMOLED, 120Hz',
    'Exynos 1580',
    '50MP OIS triple camera',
    '5,000 mAh, 45W charging',
    'IP67',
  ]),
  seed('ip-16', 'Apple iPhone 16 (128 GB)', 'Apple', 'mobiles', 187_499, 'A3287', [
    '6.1" Super Retina XDR',
    'A18 chip',
    '48MP Fusion camera',
    'Camera Control',
    'USB-C',
  ]),
  seed('rm-n14', 'Redmi Note 14 Pro (8/256)', 'Xiaomi', 'mobiles', 44_999, '24115RA8EG', [
    '6.67" 1.5K AMOLED, 120Hz',
    'Dimensity 7300-Ultra',
    '200MP OIS camera',
    '5,110 mAh, 45W charging',
    'IP68',
  ]),
  seed('lg-55uhd', 'LG 55" UHD Smart TV', 'LG', 'tv', 112_499, '55UA8450PSA', [
    '4K UHD',
    'webOS 25',
    'α7 AI Processor Gen8',
    'HDR10 Pro',
    'AI Magic Remote',
  ]),
  seed('sm-43fhd', 'Samsung 43" Full HD Smart TV', 'Samsung', 'tv', 52_999, 'UA43F5500FUXXL', [
    'Full HD (1920 × 1080)',
    'Smart TV',
    'HDR',
  ]),
  seed(
    'wp-265',
    'Whirlpool 265 L Refrigerator',
    'Whirlpool',
    'appliances',
    78_124,
    'IF INV CNV 278',
    ['265 litres', 'Double door', 'Inverter compressor'],
  ),
  seed('dk-15ac', 'Daikin 1.5 Ton Inverter AC', 'Daikin', 'appliances', 118_749, 'FTKL50UV16', [
    '1.5 Ton',
    'Inverter',
    'Copper condenser',
    'PM 2.5 filter',
  ]),
  seed('lg-8wm', 'LG 8 kg Front Load Washer', 'LG', 'appliances', 89_999, 'FHM1408BDL', [
    '8 kg',
    'Fully automatic',
    'Front load',
    'Steam wash',
  ]),
]

interface State {
  categories: Category[]
  products: Stored[]
  nextNo: number
}

const fresh = (): State => ({
  categories: structuredClone(SEED_CATEGORIES),
  products: structuredClone(SEED_PRODUCTS),
  nextNo: 1,
})

function load(): State {
  try {
    const saved = localStorage.getItem(STORAGE_KEY)
    if (saved) {
      const state = JSON.parse(saved) as State
      if (Array.isArray(state.categories) && Array.isArray(state.products)) return state
    }
  } catch {
    // Storage blocked or the saved copy is unreadable: start from the samples
  }
  return fresh()
}

let state = load()
let delayMs = 250
let isSold: (productId: string) => boolean = () => false
let clock = () => Date.now()

export function configureSampleProducts(options: { delayMs?: number; now?: () => number }) {
  if (options.delayMs !== undefined) delayMs = options.delayMs
  if (options.now) clock = options.now
}

/** Set by Loans: a product with applications can't be deleted */
export function setSoldCheck(check: (productId: string) => boolean) {
  isSold = check
}

export function resetSampleProducts() {
  state = fresh()
  try {
    localStorage.removeItem(STORAGE_KEY)
  } catch {
    // Nothing saved to clear
  }
}

const STORAGE_FULL =
  'There’s no room left in this browser for this image. Try a smaller one, or remove images from other products.'

/** Kept only when it fits; blocked storage keeps changes until the page reloads */
function commit(next: State, withImage = false) {
  try {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(next))
  } catch (error) {
    if (error instanceof DOMException && error.name === 'QuotaExceededError') {
      throw new ProductError(
        507,
        withImage ? 'Check the highlighted fields.' : 'This browser’s storage is full.',
        'STORAGE_FULL',
        withImage ? { imageUrl: STORAGE_FULL } : {},
      )
    }
  }
  state = next
}

const IMAGE_URL = /^(data:image\/(webp|jpeg|png);base64,|https?:\/\/)/

const respond = <T>(work: () => T) =>
  new Promise<T>((resolve, reject) => {
    setTimeout(() => {
      try {
        resolve(work())
      } catch (error) {
        reject(error instanceof Error ? error : new Error(String(error)))
      }
    }, delayMs)
  })

function withCategory(p: Stored): Product {
  const category = state.categories.find((c) => c.slug === p.categorySlug)
  return { ...structuredClone(p), categoryName: category?.name ?? p.categorySlug }
}

function indexOf(id: string) {
  const i = state.products.findIndex((p) => p.id === id)
  if (i < 0) throw new ProductError(404, 'This product doesn’t exist.', 'NOT_FOUND')
  return i
}

function checked(id: string, input: ProductInput) {
  const name = input.name.trim()
  const brand = input.brand.trim()
  const model = input.model?.trim() ?? ''
  const specs = (input.specs ?? []).map((s) => s.trim()).filter(Boolean)
  const imageUrl = input.imageUrl || undefined
  const fields: Record<string, string> = {}
  if (!name) fields.name = 'Enter the product name.'
  else if (state.products.some((p) => p.id !== id && p.name.toLowerCase() === name.toLowerCase())) {
    fields.name = 'A product with this name already exists.'
  }
  if (!brand) fields.brand = 'Enter the brand.'
  if (!state.categories.some((c) => c.slug === input.categorySlug)) {
    fields.categorySlug = 'Choose a category.'
  }
  if (!Number.isInteger(input.mrpPaisa / 100) || input.mrpPaisa <= 0) {
    fields.mrpPaisa = 'Enter the MRP in whole rupees.'
  }
  if (imageUrl && !IMAGE_URL.test(imageUrl)) fields.imageUrl = 'Choose a JPG, PNG or WebP image.'
  if (Object.keys(fields).length > 0) {
    throw new ProductError(422, 'Check the highlighted fields.', 'VALIDATION', fields)
  }
  return {
    name,
    brand,
    categorySlug: input.categorySlug,
    mrpPaisa: input.mrpPaisa,
    model: model || undefined,
    specs: specs.length > 0 ? specs : undefined,
    imageUrl,
  }
}

/** Read straight away, for the sample LOS */
export const productStore = {
  categories: (): Category[] => structuredClone(state.categories),
  products: (): Product[] => state.products.map(withCategory),
  find: (id: string): Product | undefined => {
    const p = state.products.find((x) => x.id === id)
    return p && withCategory(p)
  },
}

/** Like the products API will answer */
export const sampleProducts = {
  catalog: (): Promise<ProductCatalog> =>
    respond(() => ({ categories: productStore.categories(), products: productStore.products() })),

  create: (input: ProductInput): Promise<Product> =>
    respond(() => {
      const id = `p-${state.nextNo}`
      const now = new Date(clock()).toISOString()
      const p: Stored = {
        id,
        sku: id.toUpperCase(),
        ...checked(id, input),
        active: true,
        createdAt: now,
        updatedAt: now,
      }
      commit(
        { ...state, products: [...state.products, p], nextNo: state.nextNo + 1 },
        Boolean(p.imageUrl),
      )
      return withCategory(p)
    }),

  update: (id: string, input: ProductInput): Promise<Product> =>
    respond(() => {
      const i = indexOf(id)
      const p: Stored = {
        ...state.products[i]!,
        ...checked(id, input),
        updatedAt: new Date(clock()).toISOString(),
      }
      commit(
        { ...state, products: state.products.map((x, j) => (j === i ? p : x)) },
        Boolean(p.imageUrl),
      )
      return withCategory(p)
    }),

  setActive: (id: string, active: boolean): Promise<Product> =>
    respond(() => {
      const i = indexOf(id)
      const p: Stored = {
        ...state.products[i]!,
        active,
        updatedAt: new Date(clock()).toISOString(),
      }
      commit({ ...state, products: state.products.map((x, j) => (j === i ? p : x)) })
      return withCategory(p)
    }),

  remove: (id: string): Promise<void> =>
    respond(() => {
      const i = indexOf(id)
      if (isSold(id)) {
        throw new ProductError(
          409,
          'This product has been sold, so it can’t be deleted. Make it inactive instead.',
          'PRODUCT_SOLD',
        )
      }
      commit({ ...state, products: state.products.filter((_, j) => j !== i) })
    }),
}

function categoryIndexOf(slug: string) {
  const i = state.categories.findIndex((c) => c.slug === slug)
  if (i < 0) throw new ProductError(404, 'This category doesn’t exist.', 'NOT_FOUND')
  return i
}

function checkedCategory(slug: string, input: CategoryInput): Category {
  const name = input.name.trim()
  const fields: Record<string, string> = {}
  if (!name) fields.name = 'Enter the category name.'
  else if (
    state.categories.some((c) => c.slug !== slug && c.name.toLowerCase() === name.toLowerCase())
  ) {
    fields.name = 'A category with this name already exists.'
  }
  if (Object.keys(fields).length > 0) {
    throw new ProductError(422, 'Check the highlighted fields.', 'VALIDATION', fields)
  }
  return { slug, name, needsImei: input.needsImei }
}

function slugFor(name: string) {
  const base =
    name
      .toLowerCase()
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/^-+|-+$/g, '') || 'category'
  const taken = new Set(state.categories.map((c) => c.slug))
  let slug = base
  for (let n = 2; taken.has(slug); n += 1) slug = `${base}-${n}`
  return slug
}

export const sampleCategories = {
  create: (input: CategoryInput): Promise<Category> =>
    respond(() => {
      const c = checkedCategory(slugFor(input.name.trim()), input)
      commit({ ...state, categories: [...state.categories, c] })
      return structuredClone(c)
    }),

  update: (slug: string, input: CategoryInput): Promise<Category> =>
    respond(() => {
      const i = categoryIndexOf(slug)
      const c = checkedCategory(slug, input)
      commit({ ...state, categories: state.categories.map((x, j) => (j === i ? c : x)) })
      return structuredClone(c)
    }),

  remove: (slug: string): Promise<void> =>
    respond(() => {
      const i = categoryIndexOf(slug)
      if (state.products.some((p) => p.categorySlug === slug)) {
        throw new ProductError(
          409,
          'This category has products, so it can’t be deleted. Move or delete its products first.',
          'CATEGORY_IN_USE',
        )
      }
      commit({ ...state, categories: state.categories.filter((_, j) => j !== i) })
    }),
}
