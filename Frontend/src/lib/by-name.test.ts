import { describe, expect, it } from 'vitest'
import { byName } from './utils'

describe('byName', () => {
  it('sorts A–Z ignoring case and accents, as the lists on Products, Reports and Apply expect', () => {
    expect(['samsung', 'Apple', 'LG', 'Éclair', 'apple'].sort(byName)).toEqual([
      'Apple',
      'apple',
      'Éclair',
      'LG',
      'samsung',
    ])
  })
})
