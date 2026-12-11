import { describe, expect, it } from 'vitest'
import { formatInr, formatPercent, getAxisTicks } from './chart'

describe('chart helpers', () => {
  it.each([
    [15600, [0, 5000, 10000, 15000, 20000]],
    [264, [0, 100, 200, 300]],
    [12, [0, 5, 10, 15]],
    [3, [0, 1, 2, 3]],
    [10, [0, 2, 4, 6, 8, 10]],
    [0, [0, 1]],
  ])('picks round axis values up to %d', (max, ticks) => {
    expect(getAxisTicks(max)).toEqual(ticks)
  })

  it('formats money and shares', () => {
    expect(formatInr(100000)).toBe('₹1,00,000')
    expect(formatPercent(1, 3)).toBe('33.3%')
    expect(formatPercent(1, 0)).toBe('0%')
  })
})
