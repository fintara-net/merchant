import { describe, expect, it } from 'vitest'
import { emailField } from '@/lib/schemas'
import { fullName, userFormSchema, type UserFormInput } from './schemas'

const base: UserFormInput = {
  username: 'sita.sharma',
  firstName: 'Sita',
  middleName: '',
  lastName: 'Sharma',
  phoneNumber: '9800000000',
  email: 'sita@example.com',
  userType: 'super-admin',
  bankId: '',
  merchantId: '',
  status: 'active',
}

const errorPaths = (input: UserFormInput) =>
  userFormSchema.safeParse(input).error?.issues.map((i) => i.path[0]) ?? []

describe('user names', () => {
  it('joins first, middle and last name, skipping a missing middle name', () => {
    expect(fullName({ firstName: 'Prakash', middleName: 'Kumar', lastName: 'Paudel' })).toBe(
      'Prakash Kumar Paudel',
    )
    expect(fullName({ firstName: 'Sita', middleName: null, lastName: 'Sharma' })).toBe(
      'Sita Sharma',
    )
  })

  it('requires first and last name but not middle name', () => {
    expect(errorPaths(base)).toEqual([])
    expect(errorPaths({ ...base, firstName: ' ', lastName: '' })).toEqual(['firstName', 'lastName'])
  })
})

describe('user type and organisation', () => {
  it('requires a bank for bank users', () => {
    expect(errorPaths({ ...base, userType: 'bank' })).toEqual(['bankId'])
    expect(errorPaths({ ...base, userType: 'bank', bankId: 'bank_1' })).toEqual([])
  })

  it('requires a merchant and a role for merchant users', () => {
    expect(errorPaths({ ...base, userType: 'merchant' })).toEqual(['merchantId', 'roleCode'])
    expect(
      errorPaths({
        ...base,
        userType: 'merchant',
        merchantId: 'mer_1',
        roleCode: 'merchant-viewer',
      }),
    ).toEqual([])
  })

  it('keeps a role only on merchant users', () => {
    expect(
      userFormSchema.parse({
        ...base,
        userType: 'bank',
        bankId: 'bank_1',
        roleCode: 'merchant-viewer',
      }).roleCode,
    ).toBe('')
  })

  it('keeps only the link that matches the user type', () => {
    const both = { bankId: 'bank_1', merchantId: 'mer_1', roleCode: 'merchant-viewer' }
    expect(userFormSchema.parse({ ...base, ...both, userType: 'bank' })).toMatchObject({
      bankId: 'bank_1',
      merchantId: '',
    })
    expect(userFormSchema.parse({ ...base, ...both, userType: 'merchant' })).toMatchObject({
      bankId: '',
      merchantId: 'mer_1',
    })
    expect(userFormSchema.parse({ ...base, ...both, userType: 'super-admin' })).toMatchObject({
      bankId: '',
      merchantId: '',
    })
  })
})

describe('email rule (same cases as the backend)', () => {
  it.each(['sita@example.com', 'a.b+c@sub.example.np', 'X@Y.IO'])('accepts %s', (email) => {
    expect(emailField.safeParse(email).success).toBe(true)
  })

  it.each([
    'sita',
    'sita@',
    '@example.com',
    'sita@localhost',
    'Sita <sita@example.com>',
    'sita@example..com',
    'si ta@example.com',
    'sita@@example.com',
    'sita@example.',
  ])('refuses %s', (email) => {
    expect(emailField.safeParse(email).success).toBe(false)
  })
})
