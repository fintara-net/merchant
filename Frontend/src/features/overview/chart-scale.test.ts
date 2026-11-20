import { describe, expect, it } from 'vitest'
import { axisRupees, bucketLabel, niceMax } from './chart-scale'

describe('chart scale', () => {
  it('rounds the axis top up to 1, 2 or 5 times a power of ten', () => {
    expect(niceMax(0)).toBe(1)
    expect(niceMax(7)).toBe(10)
    expect(niceMax(1_200)).toBe(2_000)
    expect(niceMax(42_000)).toBe(50_000)
    expect(niceMax(50_000)).toBe(50_000)
  })

  it('writes small axis values in full and large ones compact', () => {
    expect(axisRupees(2_500)).toBe('2,500')
    expect(axisRupees(50_000)).not.toBe('50,000')
  })

  it('labels hour and day buckets in Nepal Time as sent', () => {
    expect(bucketLabel('2026-11-19T06:00', 'hour')).toBe('06:00')
    expect(bucketLabel('2026-11-09T00:00', 'day')).toBe('9 Nov')
  })
})
