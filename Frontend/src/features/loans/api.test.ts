import { describe, expect, it } from 'vitest'
import { newRequestKey } from './api'

describe('newRequestKey', () => {
  it('makes a fresh version-4 UUID each time, without needing https', () => {
    const a = newRequestKey()
    const b = newRequestKey()
    expect(a).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/)
    expect(a).not.toBe(b)
  })
})
