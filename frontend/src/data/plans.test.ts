import { act, renderHook } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { setPlanLimits, usePlans, type PlanLimits } from './plans'

const labels = (features: { label: string }[]) => features.map((feature) => feature.label)

const free: PlanLimits = { code: 'free', name: 'Free', priceInr: 0, alertsPerDay: 1, jobsPerEmail: 3, onDemand: false }

describe('plans', () => {
  it('shows the prices and limits from the plans table once the dashboard gives them', () => {
    const { result } = renderHook(() => usePlans())
    expect(result.current.pro.price).toBe('₹399')
    expect(labels(result.current.free.features)).toEqual(['1 alert / day', '3 jobs per email', 'Email only'])

    act(() =>
      setPlanLimits([
        { ...free, alertsPerDay: 2, jobsPerEmail: 5 },
        { code: 'pro', name: 'Pro', priceInr: 1499, alertsPerDay: 3, jobsPerEmail: null, onDemand: false },
      ])
    )

    expect(result.current.pro.price).toBe('₹1,499')
    expect(result.current.pro.limits.priceInr).toBe(1499)
    expect(labels(result.current.free.features)).toEqual(['2 alerts / day', '5 jobs per email', 'Email only'])
    expect(labels(result.current.pro.features)).toEqual(['3 alerts / day', 'All matching jobs', 'Email alerts'])
    // A plan the answer leaves out keeps what it had.
    expect(result.current.premium.price).toBe('₹799')
    expect(labels(result.current.premium.features)).toContain('On-demand alerts')
  })

  it('ignores an answer without plans', () => {
    const { result } = renderHook(() => usePlans())
    act(() => setPlanLimits(undefined))
    act(() => setPlanLimits([]))
    expect(result.current.free.price).toBe('₹0')
  })
})
