import { loadProductCatalog, productCatalogCache } from '@/features/products/catalog-cache'
import type { Product as StoreProduct } from '@/features/products/types'
import type { Catalog, Plan, Product, Quote, ScheduleItem } from './types'

/**
 * What can be sold on EMI: the active products from Products, with the plans worked out for
 * each. The applications themselves are saved by our backend (see applications-api.ts).
 */

/** An error the way the lending API reports one: status, code, message and field errors */
export class LosError extends Error {
  readonly status: number
  readonly code: string
  readonly fields: Record<string, string>

  constructor(status: number, message: string, code: string, fields: Record<string, string> = {}) {
    super(message)
    this.name = 'LosError'
    this.status = status
    this.code = code
    this.fields = fields
  }
}

// The EMI counts on offer, and the share of the price the bank finances (as on the backend)
const TENURES = [3, 6, 9, 12, 18]
const FINANCE_BPS = 8000
const DAY = 24 * 60 * 60 * 1000

/** The bank finances a share of the price in whole rupees; installments are whole rupees too */
export function planFor(mrpPaisa: number, financeBps: number, tenure: number): Plan {
  const loanPaisa = Math.round((mrpPaisa * financeBps) / 10_000 / 100) * 100
  const emiPaisa = Math.floor(loanPaisa / tenure / 100) * 100
  return {
    tenure,
    loanPaisa,
    downPaymentPaisa: mrpPaisa - loanPaisa,
    emiPaisa,
    lastEmiPaisa: loanPaisa - emiPaisa * (tenure - 1),
  }
}

/** A product from Products, with the plans Loans works out for it */
function loanProduct(p: StoreProduct): Product {
  const category = productCatalogCache.categories().find((c) => c.slug === p.categorySlug)
  return {
    id: p.id,
    sku: p.sku,
    name: p.name,
    brand: p.brand,
    categorySlug: p.categorySlug,
    categoryName: p.categoryName,
    mrpPaisa: p.mrpPaisa,
    financeBps: FINANCE_BPS,
    plans: TENURES.map((t) => planFor(p.mrpPaisa, FINANCE_BPS, t)),
    model: p.model,
    specs: p.specs,
    imageUrl: p.imageUrl,
    deviceLabel: category?.needsImei === false ? 'Serial Number' : 'IMEI Number',
    deviceLockEnabled: p.deviceLockEnabled,
  }
}

/** Due dates every 30 days from the start, in AD */
function scheduleFor(plan: Plan, startMs: number): ScheduleItem[] {
  return Array.from({ length: plan.tenure }, (_, i) => ({
    seq: i + 1,
    dueDate: new Date(startMs + (i + 1) * 30 * DAY).toISOString().slice(0, 10),
    amountPaisa: i === plan.tenure - 1 ? plan.lastEmiPaisa : plan.emiPaisa,
  }))
}

export const loanCatalog = {
  catalog: async (): Promise<Catalog> => {
    await loadProductCatalog()
    const products = productCatalogCache
      .products()
      .filter((p) => p.active)
      .map(loanProduct)
    return {
      categories: productCatalogCache.categories().map(({ slug, name }) => ({ slug, name })),
      brands: [...new Set(products.map((p) => p.brand))].sort(),
      products,
      // No bank sends lending rules (tenures, loan limits) yet
      banks: [],
    }
  },

  quote: async (productId: string, tenure: number): Promise<Quote> => {
    await loadProductCatalog()
    const found = productCatalogCache.find(productId)
    const p = found && loanProduct(found)
    const plan = p?.plans.find((x) => x.tenure === tenure)
    if (!p || !plan) throw new LosError(404, 'This plan isn’t available.', 'NOT_FOUND')
    return {
      productId,
      mrpPaisa: p.mrpPaisa,
      financeBps: p.financeBps,
      plan,
      schedule: scheduleFor(plan, Date.now()),
    }
  },
}
