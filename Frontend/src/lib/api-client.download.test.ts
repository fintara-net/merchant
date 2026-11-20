import { describe, expect, it } from 'vitest'
import { fileNameFrom } from './api-client'

describe('fileNameFrom', () => {
  it('reads the plain and the UTF-8 file name', () => {
    expect(fileNameFrom('attachment; filename=transactions-2026-11-20.xlsx')).toBe(
      'transactions-2026-11-20.xlsx',
    )
    expect(
      fileNameFrom(`attachment; filename="a.xlsx"; filename*=UTF-8''transactions%20b.xlsx`),
    ).toBe('transactions b.xlsx')
    expect(fileNameFrom(null)).toBeNull()
  })
})
