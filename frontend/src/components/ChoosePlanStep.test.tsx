import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { ChoosePlanStep, type PlanId } from './ChoosePlanStep'

function setup(selectedPlan: PlanId | null = null, firstName = 'Asha', availablePlans = ['pro', 'premium']) {
  const onSelectPlan = vi.fn()
  const onBack = vi.fn()
  render(
    <ChoosePlanStep
      firstName={firstName}
      selectedPlan={selectedPlan}
      availablePlans={availablePlans}
      onSelectPlan={onSelectPlan}
      onBack={onBack}
    />,
  )
  return { onSelectPlan, onBack }
}

describe('ChoosePlanStep', () => {
  it('shows the three plans and their prices', () => {
    setup()
    for (const name of ['Free', 'Pro', 'Premium']) {
      expect(screen.getByRole('heading', { name })).toBeInTheDocument()
    }
    for (const price of ['₹0', '₹399', '₹799']) {
      expect(screen.getByText(price)).toBeInTheDocument()
    }
  })

  it('selects the free plan', () => {
    const { onSelectPlan } = setup()
    fireEvent.click(screen.getByRole('button', { name: 'Continue free' }))
    expect(onSelectPlan).toHaveBeenCalledWith('free')
  })

  it('chooses a paid plan, which is paid for after the last step', () => {
    const { onSelectPlan } = setup()
    fireEvent.click(screen.getByRole('button', { name: 'Choose Pro' }))
    expect(onSelectPlan).toHaveBeenCalledWith('pro')
    fireEvent.click(screen.getByRole('button', { name: 'Choose Premium' }))
    expect(onSelectPlan).toHaveBeenCalledWith('premium')
    expect(screen.getByText(/pay after the last step/)).toBeInTheDocument()
  })

  it('marks a chosen paid plan as selected', () => {
    setup('premium')
    expect(screen.getByRole('button', { name: 'Selected Premium' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Choose Pro' })).toBeInTheDocument()
  })

  it('cannot choose a paid plan while payments for it are not set up', () => {
    const { onSelectPlan } = setup(null, 'Asha', ['pro'])
    const off = screen.getByRole('button', { name: 'Not available yet' })
    expect(off).toBeDisabled()
    fireEvent.click(off)
    expect(onSelectPlan).not.toHaveBeenCalled()
    expect(screen.getByRole('button', { name: 'Choose Pro' })).toBeEnabled()
  })

  it('marks the saved plan as selected', () => {
    setup('free')
    expect(screen.getByRole('button', { name: 'Selected Free' })).toBeInTheDocument()
  })

  it('leaves the name out of the heading when there is none', () => {
    setup(null, ' ')
    expect(screen.getByRole('heading', { name: 'Pick how fast you want jobs' })).toBeInTheDocument()
  })

  it('goes back', () => {
    const { onBack } = setup()
    fireEvent.click(screen.getByRole('button', { name: 'Back to previous step' }))
    expect(onBack).toHaveBeenCalled()
  })
})
