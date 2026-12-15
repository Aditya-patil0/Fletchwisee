import { act, renderHook } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { DEFAULT_PROFILE_LIMITS, resetProfileLimits, setProfileLimits, useProfileLimits } from './limits'

describe('profile limits', () => {
  it('start as the API defaults, with room for twenty dream companies', () => {
    const { result } = renderHook(() => useProfileLimits())
    expect(result.current).toEqual({ skillsMin: 3, skillsMax: 6, locationsMax: 2, dreamCompaniesMax: 20 })
  })

  it('follow a dashboard answer and tell the screens that use them', () => {
    const { result } = renderHook(() => useProfileLimits())
    act(() => setProfileLimits({ skillsMin: 2, skillsMax: 8, locationsMax: 5, dreamCompaniesMax: 40 }))
    expect(result.current.dreamCompaniesMax).toBe(40)
    expect(result.current.skillsMax).toBe(8)
  })

  it('ignore an answer without limits, and go back to the defaults on reset', () => {
    const { result } = renderHook(() => useProfileLimits())
    act(() => setProfileLimits({ skillsMin: 1, skillsMax: 2, locationsMax: 1, dreamCompaniesMax: 1 }))
    act(() => setProfileLimits(undefined))
    expect(result.current.dreamCompaniesMax).toBe(1)
    act(() => resetProfileLimits())
    expect(result.current).toEqual(DEFAULT_PROFILE_LIMITS)
  })
})
