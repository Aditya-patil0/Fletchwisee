import { fireEvent, render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { AlertsStep } from './AlertsStep'

function setup() {
  const onBack = vi.fn()
  const onFinish = vi.fn()
  render(<AlertsStep userEmail="asha@example.com" onBack={onBack} onFinish={onFinish} />)
  return { onBack, onFinish }
}

describe('AlertsStep', () => {
  it('shows where alerts are sent', () => {
    setup()
    expect(screen.getByText('asha@example.com')).toBeInTheDocument()
  })

  it.each(['Email', /morning/i])('includes %s on the Free plan', (name) => {
    setup()
    expect(screen.getByRole('checkbox', { name })).toBeChecked()
  })

  it.each(['WhatsApp', 'SMS', /afternoon/i, /evening/i])('does not let anyone turn on %s', (name) => {
    setup()
    const option = screen.getByRole('checkbox', { name })
    fireEvent.click(option)
    expect(option).not.toBeChecked()
    expect(option).toHaveAttribute('aria-disabled', 'true')
  })

  it('finishes with the Free plan alerts', () => {
    const { onFinish } = setup()
    fireEvent.click(screen.getByRole('button', { name: 'Finish setup' }))
    expect(onFinish).toHaveBeenCalledWith({ channels: ['email'], slots: ['morning'] })
  })

  it('goes back', () => {
    const { onBack } = setup()
    fireEvent.click(screen.getByRole('button', { name: 'Back' }))
    expect(onBack).toHaveBeenCalled()
  })
})
