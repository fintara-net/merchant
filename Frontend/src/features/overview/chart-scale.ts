import type { Overview } from './api'

const COMPACT = new Intl.NumberFormat('en-IN', { notation: 'compact', maximumFractionDigits: 1 })
const FULL = new Intl.NumberFormat('en-IN')

/** A clean axis top above the largest value: 1, 2 or 5 times a power of ten */
export function niceMax(value: number) {
  if (value <= 0) return 1
  const power = 10 ** Math.floor(Math.log10(value))
  const step = [1, 2, 5, 10].find((m) => m * power >= value) ?? 10
  return step * power
}

/** Axis label in rupees: in full under 10,000, compact above (1.2L, 3.4Cr) */
export const axisRupees = (rupees: number) =>
  rupees < 10_000 ? FULL.format(rupees) : COMPACT.format(rupees)

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec']

/** "2026-11-19T06:00" → "06:00" (hours) or "19 Nov" (days); Nepal Time already */
export function bucketLabel(start: string, bucket: Overview['bucket']) {
  if (bucket === 'hour') return start.slice(11, 16)
  const month = MONTHS[Number(start.slice(5, 7)) - 1] ?? ''
  return `${Number(start.slice(8, 10))} ${month}`
}
