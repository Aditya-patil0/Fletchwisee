import { describe, expect, it } from 'vitest'
import { PERFORMANCE_DAYS, REVENUE_MONTHS } from './adminInsights'

describe('sample insights', () => {
  it('has paid users that add up from month to month', () => {
    REVENUE_MONTHS.slice(1).forEach((month, index) => {
      const before = REVENUE_MONTHS[index]
      expect(month.pro + month.premium).toBe(
        before.pro + before.premium + month.started - month.cancelled
      )
    })
  })

  it('sends at most 300 emails a day, and none after a failed fetch run', () => {
    for (const day of PERFORMANCE_DAYS) {
      expect(day.emails.reduce((sum, count) => sum + count, 0)).toBeLessThanOrEqual(300)
      day.runs.forEach((status, slot) => {
        if (status === 'Failed') expect(day.emails[slot]).toBe(0)
      })
    }
  })
})
