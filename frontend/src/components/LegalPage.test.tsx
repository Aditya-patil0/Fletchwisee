import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { LegalPage } from './LegalPage'

describe('LegalPage', () => {
  it('shows the business details that are set, and leaves out the others', () => {
    vi.stubEnv('VITE_BUSINESS_NAME', 'Fletchwisee Labs')
    vi.stubEnv('VITE_BUSINESS_EMAIL', 'help@fletchwisee.example')
    vi.stubEnv('VITE_BUSINESS_PHONE', '')
    vi.stubEnv('VITE_BUSINESS_ADDRESS', 'Pune, Maharashtra')
    render(<LegalPage page="contact" onClose={vi.fn()} />)

    expect(screen.getByRole('link', { name: 'help@fletchwisee.example' })).toHaveAttribute(
      'href',
      'mailto:help@fletchwisee.example'
    )
    expect(screen.getByText('Address: Pune, Maharashtra')).toBeInTheDocument()
    expect(screen.queryByText(/Phone:/)).not.toBeInTheDocument()
    expect(screen.getAllByText(/Fletchwisee Labs/).length).toBeGreaterThan(0)
  })

  it('states the refund rule the payment page shows, and links the other policies', () => {
    render(<LegalPage page="refunds" onClose={vi.fn()} />)
    expect(screen.getByText(/not refunded once its period has started/)).toBeInTheDocument()
    expect(screen.getByRole('navigation', { name: 'Policies' })).toHaveTextContent(
      'Terms of ServicePrivacy PolicyCancellation & Refund PolicyContact us'
    )
    expect(screen.getByRole('link', { name: 'Terms of Service' })).toHaveAttribute('href', '/legal/terms')
  })
})
