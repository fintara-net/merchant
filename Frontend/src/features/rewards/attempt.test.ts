import { describe, expect, it } from 'vitest'
import { attemptFor, formatRupees } from './attempt'

const values = { productCode: 'TOPUP-100', mobileNumber: '9801234567', customerReference: '' }
let n = 0
const newKey = () => `key-${++n}`

describe('attemptFor', () => {
  it('starts a new attempt with a new key', () => {
    const attempt = attemptFor(null, values, newKey)
    expect(attempt.key).toMatch(/^key-/)
    expect(attempt.values).toEqual(values)
  })

  it('reuses the key when the same details are sent again after a lost answer', () => {
    const first = attemptFor(null, values, newKey)
    const again = attemptFor(first, { ...values }, newKey)
    expect(again.key).toBe(first.key)
  })

  it('gives a different reward a new key', () => {
    const first = attemptFor(null, values, newKey)
    expect(attemptFor(first, { ...values, mobileNumber: '9807654321' }, newKey).key).not.toBe(
      first.key,
    )
    expect(attemptFor(first, { ...values, productCode: 'VOUCHER' }, newKey).key).not.toBe(first.key)
  })
})

describe('formatRupees', () => {
  it('formats Indian-style grouping with two decimals', () => {
    expect(formatRupees(123456.5)).toBe('Rs 1,23,456.50')
  })
})
