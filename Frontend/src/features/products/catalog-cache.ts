import type { ProductCatalog } from './types'

/**
 * The latest products catalog, for the loan catalogue (it reads products straight away, not
 * through React Query). Refetched when stale or after a product change; a failed read keeps the last one.
 */

const FRESH_MS = 30_000

let catalog: ProductCatalog = { categories: [], products: [] }
let loadedAt = 0
let loading: Promise<void> | null = null
// Loaded on first use, so Loans works without opening Products first
let loader: () => Promise<ProductCatalog> = () =>
  import('./api').then(({ productsApi }) => productsApi.catalog())

/** For tests: where the catalog comes from */
export function setProductCatalogLoader(load: () => Promise<ProductCatalog>) {
  loader = load
  loadedAt = 0
}

export function markProductCatalogStale() {
  loadedAt = 0
}

export function loadProductCatalog(now = Date.now()): Promise<void> {
  if (now - loadedAt < FRESH_MS) return Promise.resolve()
  loading ??= loader()
    .then((c) => {
      catalog = c
      loadedAt = Date.now()
    })
    .catch(() => undefined)
    .finally(() => {
      loading = null
    })
  return loading
}

export const productCatalogCache = {
  categories: () => catalog.categories,
  products: () => catalog.products,
  /** By id, or by SKU (the sample loan applications name products by SKU) */
  find: (id: string) =>
    catalog.products.find((p) => p.id === id || p.sku.toLowerCase() === id.toLowerCase()),
}
