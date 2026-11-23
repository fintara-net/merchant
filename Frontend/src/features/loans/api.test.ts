import { describe, expect, it, vi } from 'vitest'
import { lendingBanksQueryOptions, LOANS_USE_REAL_LOS, newRequestKey } from './api'

describe('newRequestKey', () => {
  it('makes a fresh version-4 UUID each time, without needing https', () => {
    const a = newRequestKey()
    const b = newRequestKey()
    expect(a).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/)
    expect(a).not.toBe(b)
  })
})

describe('the bank list in demo mode', () => {
  it('lists the sample banks without calling LOS', async () => {
    expect(LOANS_USE_REAL_LOS).toBe(false)
    const fetchSpy = vi.spyOn(globalThis, 'fetch')
    const queryFn = lendingBanksQueryOptions.queryFn as unknown as (ctx: {
      signal: AbortSignal
    }) => Promise<{ id: string; code: string; name: string }[]>
    const banks = await queryFn({ signal: new AbortController().signal })
    expect(banks.length).toBeGreaterThan(0)
    expect(banks.every((b) => b.id && b.name)).toBe(true)
    expect(fetchSpy).not.toHaveBeenCalled()
    fetchSpy.mockRestore()
  })
})
