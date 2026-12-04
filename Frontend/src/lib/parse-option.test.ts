import { describe, expect, it } from 'vitest'
import { z } from 'zod'
import { parseOption } from './parse-option'

// As the pages' search schemas declare their select fields
const status = z.enum(['success', 'failed']).optional().catch(undefined)
const range = z.enum(['today', '7d', '30d'])

describe('parseOption', () => {
  it('passes an allowed value through', () => {
    expect(parseOption(status, 'failed')).toBe('failed')
    expect(parseOption(range, '7d')).toBe('7d')
  })

  it('turns "All" (an empty value) into undefined', () => {
    expect(parseOption(status, '')).toBeUndefined()
  })

  it('turns a value that is not allowed into undefined, as the URL schema would', () => {
    expect(parseOption(status, 'refunded')).toBeUndefined()
    expect(parseOption(range, 'yesterday')).toBeUndefined()
  })
})
