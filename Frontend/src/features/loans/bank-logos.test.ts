import { describe, expect, it } from 'vitest'
import { bankInitials, bankLogo } from './bank-logos'

describe('bank logos', () => {
  it('finds a logo by the bank code LOS sends, in any case', () => {
    expect(bankLogo('SIDDNPKA')).toBeTruthy()
    expect(bankLogo(' nabilnpka ')).toBeTruthy()
    expect(bankLogo('SCBLNPKA')).toBeTruthy()
    expect(bankLogo('MALANPKA')).toBeTruthy()
  })

  it('has none for a bank without a file, so its initials show', () => {
    expect(bankLogo('NICANPKA')).toBeNull()
    expect(bankLogo(null)).toBeNull()
    expect(bankInitials('Global IME Bank Ltd')).toBe('GIB')
    expect(bankInitials('NIC Asia Bank')).toBe('NAB')
  })
})
