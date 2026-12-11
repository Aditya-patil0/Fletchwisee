import { act, renderHook } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { allowedPath, dashboardTabFromPath, isAdminPath, navigate, usePath } from './navigation'

describe('allowedPath', () => {
  it.each([
    // address, highest completed step, page
    ['/', -1, '/onboarding/personal'],
    ['/', 2, '/onboarding/plan'],
    ['/', 5, '/dashboard'],
    ['/onboarding/personal', 2, '/onboarding/personal'],
    ['/onboarding/plan', 0, '/onboarding/preferences'],
    ['/onboarding/done', 5, '/onboarding/done'],
    ['/dashboard/jobs', 3, '/onboarding/alerts'],
    ['/dashboard/jobs', 5, '/dashboard/jobs'],
    ['/dashboard/unknown', 5, '/dashboard'],
    ['/admin', 5, '/dashboard'],
  ])('%s with step %i completed opens %s', (path, completed, page) => {
    expect(allowedPath(path, completed)).toBe(page)
  })
})

describe('addresses', () => {
  it('finds the dashboard tab, and falls back to home', () => {
    expect(dashboardTabFromPath('/dashboard/alerts')).toBe('alerts')
    expect(dashboardTabFromPath('/dashboard')).toBe('home')
    expect(dashboardTabFromPath('/somewhere')).toBe('home')
  })

  it('opens the resume tab only when it is switched on', () => {
    expect(dashboardTabFromPath('/dashboard/resume')).toBe('home')
    vi.stubEnv('VITE_RESUME_ENABLED', 'true')
    expect(dashboardTabFromPath('/dashboard/resume')).toBe('resume')
  })

  it('recognises admin addresses only', () => {
    expect(isAdminPath('/admin')).toBe(true)
    expect(isAdminPath('/admin/users?filter=failed-email')).toBe(true)
    expect(isAdminPath('/administrator')).toBe(false)
  })

  it('follows navigate, and does not add the same page twice', () => {
    const { result } = renderHook(() => usePath())
    const before = window.history.length
    act(() => navigate('/dashboard/jobs'))
    act(() => navigate('/dashboard/jobs'))
    expect(result.current).toBe('/dashboard/jobs')
    expect(window.history.length).toBe(before + 1)
    act(() => navigate('/dashboard', { replace: true }))
    expect(result.current).toBe('/dashboard')
    expect(window.history.length).toBe(before + 1)
  })
})
