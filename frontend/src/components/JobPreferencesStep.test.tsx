import { useState } from 'react'
import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { setProfileLimits } from '../data/limits'
import { SAMPLE_ROLES } from '../data/roles'
import { JobPreferencesStep, type JobPreferencesData } from './JobPreferencesStep'

const VALID: JobPreferencesData = {
  primaryRole: 'Frontend Engineer',
  secondaryRole: '',
  workModes: ['Hybrid'],
  preferredLocations: ['Pune'],
}

// The step's data lives in its parent, so the tests need a small stateful one.
function Harness({ initial, onNext }: { initial: JobPreferencesData; onNext: () => void }) {
  const [data, setData] = useState(initial)
  return <JobPreferencesStep roles={SAMPLE_ROLES} data={data} onChange={setData} onBack={() => {}} onNext={onNext} />
}

function setup(changes: Partial<JobPreferencesData> = {}) {
  const onNext = vi.fn()
  render(<Harness initial={{ ...VALID, ...changes }} onNext={onNext} />)
  return onNext
}

const click = (name: string) => fireEvent.click(screen.getByRole('button', { name }))

describe('JobPreferencesStep', () => {
  it('continues with valid preferences', () => {
    const onNext = setup()
    click('Next')
    expect(onNext).toHaveBeenCalledWith(VALID)
  })

  it('requires a primary role and a work mode', () => {
    const onNext = setup({ primaryRole: '', workModes: [] })
    click('Next')
    expect(screen.getByText('Select a primary software role.')).toBeInTheDocument()
    expect(screen.getByText('Select at least one work mode.')).toBeInTheDocument()
    expect(onNext).not.toHaveBeenCalled()
  })

  it.each(['Hybrid', 'Onsite'] as const)('requires a city for %s', (mode) => {
    const onNext = setup({ workModes: [mode], preferredLocations: [] })
    click('Next')
    expect(screen.getByText(/add at least one preferred city/i)).toBeInTheDocument()
    expect(onNext).not.toHaveBeenCalled()
  })

  it('needs no city for remote work, and drops any chosen earlier', () => {
    const onNext = setup()
    click('Remote')
    click('Hybrid')
    click('Next')
    expect(onNext).toHaveBeenCalledWith({ ...VALID, workModes: ['Remote'], preferredLocations: [] })
  })

  it('does not offer the primary role as the second role', () => {
    setup()
    fireEvent.click(screen.getByLabelText('Secondary role'))
    expect(screen.getByRole('option', { name: /backend engineer/i })).toBeInTheDocument()
    expect(screen.queryByRole('option', { name: /frontend engineer/i })).not.toBeInTheDocument()
  })

  it('clears the second role when it is picked as the primary role', () => {
    const onNext = setup({ secondaryRole: 'Backend Engineer' })
    fireEvent.click(screen.getByLabelText('Primary role'))
    fireEvent.click(screen.getByRole('option', { name: /backend engineer/i }))
    click('Next')
    expect(onNext).toHaveBeenCalledWith({ ...VALID, primaryRole: 'Backend Engineer', secondaryRole: '' })
  })

  it('allows as many cities as the admins set', () => {
    setProfileLimits({ skillsMin: 3, skillsMax: 6, locationsMax: 3, dreamCompaniesMax: 20 })
    setup({ preferredLocations: ['Pune', 'Mumbai'] })
    expect(screen.getByText('2/3 selected')).toBeInTheDocument()
    expect(screen.getByText('Preferred locations (max 3)')).toBeInTheDocument()
    expect(screen.getByRole('combobox')).not.toBeDisabled()
  })

  it('stops at two cities', () => {
    setup({ preferredLocations: ['Pune', 'Mumbai'] })
    expect(screen.getByText('2/2 selected')).toBeInTheDocument()
    expect(screen.getByRole('combobox')).toBeDisabled()
    click('Remove Mumbai')
    expect(screen.getByText('1/2 selected')).toBeInTheDocument()
  })
})
