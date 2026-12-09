import { describe, expect, it } from 'vitest'
import { PERMISSIONS } from '@/features/permissions'
import { firstAllowedPath, isNavGroup, NAV_ENTRIES } from './nav-items'

const allItems = NAV_ENTRIES.flatMap((entry) => (isNavGroup(entry) ? entry.children : [entry]))

describe('the menu', () => {
  it('has no Overview page', () => {
    expect(allItems.map((item) => item.to)).not.toContain('/')
    expect(allItems.map((item) => item.label)).not.toContain('Overview')
  })

  it('sends the Super Admin, who holds every permission, to Transactions after sign-in', () => {
    expect(firstAllowedPath(Object.values(PERMISSIONS))).toBe('/transactions')
  })

  it('lists Brands under Products, for whoever may see brands', () => {
    const brands = allItems.find((item) => item.to === '/brands')
    expect(brands?.label).toBe('Brands')
    expect(brands?.permission).toBe('product_brands:read')
  })
})
