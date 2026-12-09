import { describe, expect, it } from 'vitest'
import {
  canHoldAction,
  canHoldArea,
  roleFormSchema,
  toggleAction,
  toggleArea,
  type PermissionArea,
} from './schemas'

const users: PermissionArea = {
  code: 'users',
  name: 'Users',
  allowedForMerchants: true,
  actions: [
    { key: 'read', label: 'View' },
    { key: 'create', label: 'Add' },
    { key: 'lock', label: 'Lock and unlock' },
  ],
  bankActions: ['read'],
}

describe('toggleAction', () => {
  it('ticks View along with any other action', () => {
    expect(toggleAction({}, users, 'lock', true)).toEqual({ users: ['read', 'lock'] })
  })

  it('keeps actions in catalogue order', () => {
    expect(toggleAction({ users: ['read', 'lock'] }, users, 'create', true)).toEqual({
      users: ['read', 'create', 'lock'],
    })
  })

  it('removes only the unticked action', () => {
    expect(toggleAction({ users: ['read', 'lock'] }, users, 'lock', false)).toEqual({
      users: ['read'],
    })
  })

  it('clears the area when View is unticked', () => {
    expect(toggleAction({ users: ['read', 'lock'] }, users, 'read', false)).toEqual({})
  })

  it('leaves other areas alone', () => {
    expect(toggleAction({ transactions: ['read'] }, users, 'read', true)).toEqual({
      transactions: ['read'],
      users: ['read'],
    })
  })
})

describe('toggleArea', () => {
  it('ticks and clears every action in the area', () => {
    const all = toggleArea({}, users, true)
    expect(all).toEqual({ users: ['read', 'create', 'lock'] })
    expect(toggleArea(all, users, false)).toEqual({})
  })
})

describe('roleFormSchema', () => {
  const valid = { name: 'Cashier', description: '', permissions: { transactions: ['read'] } }

  it('accepts a named role with a permission', () => {
    expect(roleFormSchema.safeParse(valid).success).toBe(true)
  })

  it('requires a name and at least one permission', () => {
    const result = roleFormSchema.safeParse({ name: ' ', description: '', permissions: {} })
    expect(result.error?.issues.map((i) => i.path[0])).toEqual(['name', 'permissions'])
  })
})

describe('canHoldArea', () => {
  const issuingBanks: PermissionArea = {
    ...users,
    code: 'issuing_banks',
    allowedForMerchants: false,
    bankActions: [],
  }
  const lending: PermissionArea = { ...users, code: 'lending', bankActions: [] }

  it('lets only the Super Admin role hold areas that show every organisation', () => {
    expect(canHoldArea({ appliesTo: 'fintara' }, issuingBanks)).toBe(true)
    expect(canHoldArea({ appliesTo: 'bank' }, issuingBanks)).toBe(false)
    expect(canHoldArea({ appliesTo: 'merchant' }, issuingBanks)).toBe(false)
    expect(canHoldArea(undefined, issuingBanks)).toBe(false)
  })

  it('lets merchant roles hold the scoped areas', () => {
    expect(canHoldArea({ appliesTo: 'merchant' }, lending)).toBe(true)
    expect(canHoldArea(undefined, users)).toBe(true)
  })

  it('lets the Bank role hold only what bank users can use', () => {
    expect(canHoldArea({ appliesTo: 'bank' }, users)).toBe(true)
    expect(canHoldArea({ appliesTo: 'bank' }, lending)).toBe(false)
  })
})

describe('canHoldAction', () => {
  it('limits the Bank role to its own actions', () => {
    expect(canHoldAction({ appliesTo: 'bank' }, users, 'read')).toBe(true)
    expect(canHoldAction({ appliesTo: 'bank' }, users, 'create')).toBe(false)
  })

  it('leaves other roles every action of an area they can hold', () => {
    expect(canHoldAction({ appliesTo: 'merchant' }, users, 'create')).toBe(true)
    expect(canHoldAction(undefined, users, 'lock')).toBe(true)
  })
})
