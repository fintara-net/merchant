import { describe, expect, it } from 'vitest'
import { newRequestKey, NOT_PARTNER_BANK_CODES } from './api'

describe('newRequestKey', () => {
  it('makes a fresh version-4 UUID each time, without needing https', () => {
    const a = newRequestKey()
    const b = newRequestKey()
    expect(a).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/)
    expect(a).not.toBe(b)
  })
})

describe('partner banks', () => {
  it('never offers NIC Asia, which is not a partner bank', () => {
    expect(NOT_PARTNER_BANK_CODES.has('NICANPKA')).toBe(true)
    expect(NOT_PARTNER_BANK_CODES.has('SIDDNPKA')).toBe(false)
  })
})
