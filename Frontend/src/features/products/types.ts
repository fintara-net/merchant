/**
 * Products: the models a store sells (e.g. "Apple iPhone 16 (128 GB)"), each in a category.
 * One product is sold many times; each sale records that unit's IMEI or serial number on the
 * loan application, not here. Loans reads these to sell on EMI and works out the plans itself.
 */

export interface Category {
  slug: string
  name: string
  /** Units are identified by IMEI (phones); otherwise by serial number */
  needsImei: boolean
}

/** What the store fills in to add or edit a category; the slug is made from the name once */
export interface CategoryInput {
  name: string
  needsImei: boolean
}

export interface Product {
  id: string
  sku: string
  name: string
  brand: string
  categorySlug: string
  /** The category's name, filled in when the products are read */
  categoryName: string
  mrpPaisa: number
  /** The maker's model number, e.g. "SM-A566E" */
  model?: string
  /** Key specifications, shown on the new loan application page */
  specs?: string[]
  /** A photo of the product; a data URL until the products API stores the file */
  imageUrl?: string
  /** Inactive products stay for past sales and reports but can't be sold */
  active: boolean
  createdAt: string
  updatedAt: string
}

/** What the store fills in to add or edit a product */
export interface ProductInput {
  name: string
  brand: string
  categorySlug: string
  mrpPaisa: number
  model?: string
  specs?: string[]
  imageUrl?: string
}

export interface ProductCatalog {
  categories: Category[]
  products: Product[]
}
