import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { ChoosePlanStep, type PlanId } from './ChoosePlanStep'

function setup(selectedPlan: PlanId | null = null, firstName = 'Asha') {
  const onSelectPlan = vi.fn()
  const onBack = vi.fn()
  render(
    <ChoosePlanStep
      firstName={firstName}
      selectedPlan={selectedPlan}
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

  it('sends paid plans to the dashboard instead of choosing them here', () => {
    const { onSelectPlan } = setup()
    const buttons = screen.getAllByRole('button', { name: 'Upgrade from your dashboard' })
    expect(buttons).toHaveLength(2)
    buttons.forEach((button) => {
      expect(button).toBeDisabled()
      fireEvent.click(button)
    })
    expect(onSelectPlan).not.toHaveBeenCalled()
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
