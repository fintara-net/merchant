import { describe, expect, it } from 'vitest'
import { userListLayout } from './layout'

describe('userListLayout', () => {
  it('groups merchant users per merchant for the super admin', () => {
    expect(userListLayout({ viewer: 'super-admin' })).toEqual({ others: true, merchants: true })
  })

  it('follows the user type filter', () => {
    expect(userListLayout({ viewer: 'super-admin', type: 'merchant' })).toEqual({
      others: false,
      merchants: true,
    })
    expect(userListLayout({ viewer: 'super-admin', type: 'bank' })).toEqual({
      others: true,
      merchants: false,
    })
    expect(userListLayout({ viewer: 'super-admin', type: 'super-admin' })).toEqual({
      others: true,
      merchants: false,
    })
  })

  it('keeps one merchant’s users as a flat list (its Branch and Outlet filters apply)', () => {
    expect(userListLayout({ viewer: 'super-admin', merchant: 'm1' })).toEqual({
      others: false,
      merchants: false,
    })
  })

  it('keeps the flat list for merchant and bank users', () => {
    for (const viewer of ['merchant', 'bank', undefined] as const) {
      expect(userListLayout({ viewer })).toEqual({ others: false, merchants: false })
    }
  })
})
