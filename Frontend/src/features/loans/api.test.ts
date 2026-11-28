import { describe, expect, it } from 'vitest'
import { NOT_PARTNER_BANK_CODES } from './api'

describe('partner banks', () => {
  it('never offers NIC Asia, which is not a partner bank', () => {
    expect(NOT_PARTNER_BANK_CODES.has('NICANPKA')).toBe(true)
    expect(NOT_PARTNER_BANK_CODES.has('SIDDNPKA')).toBe(false)
  })
})
