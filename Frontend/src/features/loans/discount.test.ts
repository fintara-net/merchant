import { describe, expect, it } from 'vitest'
import { readDiscount } from './format'

const MRP = 18_749_900 // Rs. 1,87,499

describe('readDiscount', () => {
  it('reads nothing typed as no discount', () => {
    expect(readDiscount('', 'amount', MRP)).toEqual({ paisa: 0, error: null })
    expect(readDiscount(' ', 'percent', MRP)).toEqual({ paisa: 0, error: null })
  })

  it('takes a flat amount in rupees', () => {
    expect(readDiscount('1500.50', 'amount', MRP)).toEqual({ paisa: 150_050, error: null })
  })

  it('works out a percentage of the MRP, to the nearest paisa', () => {
    expect(readDiscount('10', 'percent', MRP)).toEqual({ paisa: 1_874_990, error: null })
    expect(readDiscount('2.5', 'percent', MRP)).toEqual({ paisa: 468_748, error: null })
  })

  it('refuses a discount that reaches the MRP', () => {
    expect(readDiscount('187499', 'amount', MRP).error).toBe('Enter a discount less than the MRP.')
    expect(readDiscount('100', 'percent', MRP).error).toBe('Enter a percentage below 100.')
  })
})
