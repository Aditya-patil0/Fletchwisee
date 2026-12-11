import type { ComponentProps } from 'react'
import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { AllSetStep } from './AllSetStep'

function setup(changes: Partial<ComponentProps<typeof AllSetStep>> = {}) {
  const onOpenDashboard = vi.fn()
  render(
    <AllSetStep
      firstName="Asha"
      primaryRole="Backend Developer"
      workModes={['Hybrid']}
      preferredLocations={['Pune, Maharashtra', 'Mumbai, Maharashtra']}
      currentCity="Nashik, Maharashtra"
      plan="free"
      alertSlots={['morning']}
      celebrating={false}
      onOpenDashboard={onOpenDashboard}
      {...changes}
    />,
  )
  return onOpenDashboard
}

describe('AllSetStep', () => {
  it('sums up the choices', () => {
    setup()
    for (const text of ['Backend', 'Hybrid', 'Pune, Mumbai', 'Free']) {
      expect(screen.getByText(text)).toBeInTheDocument()
    }
    expect(screen.getByText('Your first alert lands tomorrow at 7:30 AM')).toBeInTheDocument()
  })

  it('shows no city for remote work', () => {
    setup({ workModes: ['Remote'], preferredLocations: [] })
    expect(screen.getByText('Remote anywhere')).toBeInTheDocument()
  })

  it('opens the dashboard', () => {
    const onOpenDashboard = setup()
    fireEvent.click(screen.getByRole('button', { name: 'Open my dashboard' }))
    expect(onOpenDashboard).toHaveBeenCalled()
  })
})
