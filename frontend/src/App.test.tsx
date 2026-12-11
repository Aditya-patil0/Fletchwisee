import { fireEvent, render, screen, within } from '@testing-library/react'
import { beforeEach, describe, expect, it } from 'vitest'
import App from './App'
import type { UserProfileData } from './components/PersonalDetailsCard'
import { loadOnboarding, saveOnboarding } from './lib/onboarding'
import { findAccountByEmail, saveStoredAccount } from './lib/accounts'
import { loadTheme } from './lib/theme'

const SAVED_PROFILE: UserProfileData = {
  fullName: 'Asha Rao',
  email: 'user@example.com',
  authProvider: 'password',
  countryIso: 'IN',
  phoneNumber: '9000000000',
  city: 'Pune',
  isWhatsApp: true,
  linkedinUrl: '',
  photoDataUrl: null,
}

function enterEmail(email: string) {
  fireEvent.change(screen.getByLabelText('Email address'), { target: { value: email } })
  fireEvent.click(screen.getByRole('button', { name: 'Next' }))
}

describe('App', () => {
  beforeEach(() => {
    window.localStorage.clear()
    window.history.replaceState(null, '', '/')
  })

  it('opens on the sign-in screen', () => {
    render(<App />)
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1)
    expect(screen.getByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Continue with Google' })).toBeEnabled()
  })

  it('asks for an email when the field is empty', () => {
    render(<App />)
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Enter your email address to continue.')
  })

  it('rejects an invalid email', () => {
    render(<App />)
    enterEmail('not-an-email')
    expect(screen.getByRole('alert')).toHaveTextContent('Please enter a valid email address.')
  })

  it('moves to the password step after a valid email', async () => {
    render(<App />)
    enterEmail('user@example.com')
    expect(await screen.findByRole('heading', { name: 'Enter password' })).toBeInTheDocument()
    expect(screen.getByText('user@example.com')).toBeInTheDocument()
  })

  it('starts onboarding at personal details after sign-in', async () => {
    render(<App />)
    enterEmail('user@example.com')
    const password = await screen.findByLabelText('Password')
    fireEvent.change(password, { target: { value: 'test-password' } })
    fireEvent.submit(password.closest('form')!)
    expect(await screen.findByRole('heading', { name: 'First, a little about you' })).toBeInTheDocument()
    expect(screen.getByLabelText('Full name')).toHaveValue('User')
  })

  it('fills in details saved earlier, and can switch account', async () => {
    saveOnboarding('user@example.com', { profile: SAVED_PROFILE })
    render(<App />)
    enterEmail('user@example.com')
    const password = await screen.findByLabelText('Password')
    fireEvent.change(password, { target: { value: 'test-password' } })
    fireEvent.submit(password.closest('form')!)
    expect(await screen.findByLabelText('Full name')).toHaveValue('Asha Rao')
    expect(screen.getByLabelText('Mobile number')).toHaveValue('9000000000')

    fireEvent.click(screen.getByRole('button', { name: 'Switch account' }))
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
  })

  it('moves through the onboarding steps and saves the answers', async () => {
    saveOnboarding('user@example.com', { profile: SAVED_PROFILE })
    render(<App />)
    enterEmail('user@example.com')
    const password = await screen.findByLabelText('Password')
    fireEvent.change(password, { target: { value: 'test-password' } })
    fireEvent.submit(password.closest('form')!)
    await screen.findByLabelText('Full name')

    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByRole('heading', { name: 'What roles are you looking for?' })).toBeInTheDocument()
    // The current city is suggested as the first preferred location.
    expect(screen.getByRole('button', { name: 'Remove Pune' })).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByRole('heading', { name: /tell us what you're great at/i })).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByRole('heading', { name: 'Pick how fast you want jobs, Asha' })).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Continue free' }))
    expect(await screen.findByRole('heading', { name: 'Where should we reach you?' })).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Finish setup' }))
    expect(await screen.findByRole('heading', { name: /you're all set, asha!/i })).toBeInTheDocument()
    expect(loadOnboarding('user@example.com')).toMatchObject({
      profile: { fullName: 'Asha Rao' },
      preferences: { preferredLocations: ['Pune'] },
      skillsCompanies: { experience: '1–3 yrs' },
      selectedPlan: 'free',
      alerts: { channels: ['email'], slots: ['morning'] },
    })

    // Every finished step can be reopened from the sidebar.
    fireEvent.click(screen.getAllByRole('button', { name: 'Alerts' })[0])
    await screen.findByRole('heading', { name: 'Where should we reach you?' })
    fireEvent.click(screen.getByRole('button', { name: 'Back' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Back to previous step' }))
    await screen.findByRole('heading', { name: /tell us what you're great at/i })
    fireEvent.click(screen.getByRole('button', { name: 'Back' }))
    await screen.findByRole('heading', { name: 'What roles are you looking for?' })
    fireEvent.click(screen.getByRole('button', { name: 'Back' }))
    expect(await screen.findByLabelText('Full name')).toHaveValue('Asha Rao')

    // The last step opens the dashboard. The light theme applies there only.
    fireEvent.click(screen.getAllByRole('button', { name: 'All set' })[0])
    fireEvent.click(await screen.findByRole('button', { name: 'Open my dashboard' }))
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Asha')
    fireEvent.click(screen.getByRole('button', { name: 'Light mode' }))
    expect(document.documentElement).not.toHaveClass('dark')
    expect(loadTheme()).toBe('light')

    // Dashboard changes are saved at once.
    fireEvent.click(screen.getAllByRole('button', { name: 'Alerts' })[0])
    fireEvent.click(screen.getByRole('switch', { name: 'Job alerts' }))
    expect(screen.getByText('Paused')).toBeInTheDocument()
    fireEvent.click(screen.getAllByRole('button', { name: 'Resume' })[0])
    fireEvent.change(screen.getByLabelText('Resume file'), {
      target: { files: [new File(['cv'], 'asha.pdf')] },
    })
    expect(screen.getByText('asha.pdf')).toBeInTheDocument()
    expect(loadOnboarding('user@example.com')).toMatchObject({
      alertsEnabled: false,
      skillsCompanies: { resume: { name: 'asha.pdf' } },
    })
    fireEvent.click(screen.getAllByRole('button', { name: 'Profile' })[0])
    fireEvent.click(screen.getByRole('button', { name: /^Personal details/ }))
    fireEvent.change(screen.getByLabelText('Full name'), { target: { value: 'Asha Iyer' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save' }))
    expect(screen.getByRole('heading', { name: 'Asha Iyer' })).toBeInTheDocument()
    expect(loadOnboarding('user@example.com')?.profile?.fullName).toBe('Asha Iyer')

    // Deleting the account clears it and returns to sign-in, which is always dark.
    saveStoredAccount({
      email: 'user@example.com',
      name: 'Asha',
      password: 'test-password',
      createdAt: '2026-01-01T00:00:00.000Z',
    })
    fireEvent.click(screen.getByRole('button', { name: 'Delete account' }))
    const dialog = screen.getByRole('dialog', { name: 'Delete your account?' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete account' }))
    expect(screen.getByLabelText(/email/i)).toBeInTheDocument()
    expect(document.documentElement).toHaveClass('dark')
    expect(loadOnboarding('user@example.com')).toBeNull()
    expect(findAccountByEmail('user@example.com')).toBeNull()
  })

  it('rejects a password that is too short', async () => {
    render(<App />)
    enterEmail('user@example.com')
    const password = await screen.findByLabelText('Password')
    fireEvent.change(password, { target: { value: '123' } })
    fireEvent.submit(password.closest('form')!)
    expect(screen.getByRole('alert')).toHaveTextContent('at least 6 characters')
  })

  it('opens the terms dialog', async () => {
    render(<App />)
    fireEvent.click(screen.getByRole('button', { name: 'Terms' }))
    expect(await screen.findByRole('dialog')).toBeInTheDocument()
  })
})
