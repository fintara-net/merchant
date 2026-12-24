import { describe, expect, it } from 'vitest'
import { withDisplayName } from './bank-names'

describe('withDisplayName', () => {
  it('renames the test banks and keeps their id and code', () => {
    expect(
      withDisplayName({ id: '1', code: 'MOCK_BANK_A', name: 'Mock Bank A', shortName: 'MBA' }),
    ).toEqual({ id: '1', code: 'MOCK_BANK_A', name: 'Fintara Bank Limited', shortName: 'FB' })
    expect(withDisplayName({ id: '2', code: 'MOCK_BANK_B', name: 'Mock Bank B' })).toEqual({
      id: '2',
      code: 'MOCK_BANK_B',
      name: 'Digiverse Bank Limited',
    })
  })

  it('leaves every other bank as the gateway sends it', () => {
    const bank = { id: '3', code: 'SIDDNPKA', name: 'Siddhartha Bank' }
    expect(withDisplayName(bank)).toBe(bank)
  })
})
