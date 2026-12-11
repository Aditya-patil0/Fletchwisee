import { fireEvent, render, screen, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'
import type { UserProfileData } from './components/PersonalDetailsCard'
import { loadOnboarding, saveOnboarding } from './lib/onboarding'
import { loadTheme } from './lib/theme'

// Google's real button needs its script, so use a plain one that gives back a fake token.
vi.mock('./auth/google', () => ({
  isGoogleConfigured: true,
  renderGoogleButton: async (container: HTMLElement, onCredential: (token: string) => void) => {
    const button = document.createElement('button')
    button.textContent = 'Continue with Google'
    button.onclick = () => onCredential('google-token')
    container.replaceChildren(button)
  },
}))

const USER = {
  id: '1',
  email: 'user@example.com',
  fullName: 'Asha Rao',
  avatarUrl: null,
  plan: 'free',
  role: 'user',
  onboardingCompleted: false,
}

const SAVED_PROFILE: UserProfileData = {
  fullName: 'Asha Rao',
  email: 'user@example.com',
  countryIso: 'IN',
  phoneNumber: '9000000000',
  city: 'Pune',
  isWhatsApp: true,
  linkedinUrl: '',
  photoDataUrl: null,
}

/** A stand-in for the API. Each test can change what an address answers. */
const answers: Record<string, () => Response> = {}
const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
  void init
  const answer = answers[url]
  if (!answer) throw new TypeError('Failed to fetch')
  return answer()
})

async function signIn() {
  fireEvent.click(await screen.findByRole('button', { name: 'Continue with Google' }))
}

describe('App', () => {
  beforeEach(() => {
    window.localStorage.clear()
    answers['/api/me'] = () => new Response(null, { status: 401 })
    answers['/api/auth/google'] = () => Response.json(USER)
    answers['/api/auth/logout'] = () => new Response(null, { status: 204 })
    fetchMock.mockClear()
    vi.stubGlobal('fetch', fetchMock)
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('opens on the sign-in screen without a session', async () => {
    render(<App />)
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1)
    expect(await screen.findByRole('button', { name: 'Continue with Google' })).toBeEnabled()
  })

  it('sends the Google token to the API and starts onboarding', async () => {
    render(<App />)
    await signIn()
    expect(await screen.findByRole('heading', { name: 'First, a little about you' })).toBeInTheDocument()
    expect(screen.getByLabelText('Full name')).toHaveValue('Asha Rao')
    expect(screen.getByText('user@example.com')).toBeInTheDocument()
    const [, request] = fetchMock.mock.calls.find(([url]) => url === '/api/auth/google')!
    expect(request).toMatchObject({ method: 'POST', body: '{"credential":"google-token"}' })
  })

  it('shows why sign-in was refused, and lets the user try again', async () => {
    answers['/api/auth/google'] = () =>
      Response.json({ title: 'This account is disabled.' }, { status: 403 })
    render(<App />)
    await signIn()
    expect(await screen.findByRole('alert')).toHaveTextContent('This account is disabled.')

    answers['/api/auth/google'] = () => Response.json({ title: 'Secret detail' }, { status: 500 })
    await signIn()
    expect(await screen.findByText('Something went wrong. Please try again.')).toBeInTheDocument()

    delete answers['/api/auth/google']
    await signIn()
    expect(await screen.findByText(/Could not reach Fletchwise/)).toBeInTheDocument()

    answers['/api/auth/google'] = () => Response.json(USER)
    await signIn()
    expect(await screen.findByLabelText('Full name')).toBeInTheDocument()
  })

  it('keeps the user signed in after a reload, and continues where they stopped', async () => {
    answers['/api/me'] = () => Response.json(USER)
    saveOnboarding('user@example.com', { profile: SAVED_PROFILE })
    render(<App />)
    expect(await screen.findByRole('heading', { name: 'What roles are you looking for?' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/onboarding/preferences')
    fireEvent.click(screen.getByRole('button', { name: 'Back' }))
    expect(await screen.findByLabelText('Mobile number')).toHaveValue('9000000000')
    expect(screen.queryByRole('heading', { name: 'Welcome' })).not.toBeInTheDocument()
  })

  it('opens the dashboard when onboarding was finished before', async () => {
    answers['/api/me'] = () => Response.json(USER)
    saveOnboarding('user@example.com', {
      profile: SAVED_PROFILE,
      alerts: { channels: ['email'], slots: ['morning'] },
    })
    render(<App />)
    expect(await screen.findByRole('button', { name: 'Light mode' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/dashboard')
  })

  it('opens the page in the address after sign-in, and follows the Back button', async () => {
    window.history.replaceState(null, '', '/dashboard/jobs')
    saveOnboarding('user@example.com', {
      profile: SAVED_PROFILE,
      alerts: { channels: ['email'], slots: ['morning'] },
    })
    render(<App />)
    await signIn()
    expect(await screen.findByRole('heading', { name: 'Matched jobs' })).toBeInTheDocument()

    fireEvent.click(screen.getAllByRole('button', { name: 'Plan' })[0])
    expect(window.location.pathname).toBe('/dashboard/plan')
    window.history.back()
    expect(await screen.findByRole('heading', { name: 'Matched jobs' })).toBeInTheDocument()
  })

  it('signs out only when the API confirms it', async () => {
    delete answers['/api/auth/logout']
    render(<App />)
    await signIn()
    fireEvent.click(await screen.findByRole('button', { name: 'Switch account' }))
    expect(await screen.findByText(/Could not sign you out/)).toBeInTheDocument()
    expect(screen.getByLabelText('Full name')).toBeInTheDocument()

    answers['/api/auth/logout'] = () => new Response(null, { status: 204 })
    fireEvent.click(screen.getByRole('button', { name: 'Switch account' }))
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
  })

  it('can be opened in development without the API', async () => {
    for (const url of Object.keys(answers)) delete answers[url]
    render(<App />)
    fireEvent.click(await screen.findByRole('button', { name: /sample user/ }))
    expect(await screen.findByLabelText('Full name')).toHaveValue('Sample User')
    fireEvent.click(screen.getByRole('button', { name: 'Switch account' }))
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
  })

  it('moves through the onboarding steps and saves the answers', async () => {
    vi.stubEnv('VITE_RESUME_ENABLED', 'true')
    // Step 1 is already saved, so ask for it by address to start there.
    window.history.replaceState(null, '', '/onboarding/personal')
    saveOnboarding('user@example.com', { profile: SAVED_PROFILE })
    render(<App />)
    await signIn()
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

    // Deleting the saved data signs the user out. The sign-in screen is always dark.
    fireEvent.click(screen.getByRole('button', { name: 'Delete saved data' }))
    const dialog = screen.getByRole('dialog', { name: 'Delete your saved data?' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete saved data' }))
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
    expect(document.documentElement).toHaveClass('dark')
    expect(loadOnboarding('user@example.com')).toBeNull()
  })

  it('opens the terms dialog', async () => {
    render(<App />)
    fireEvent.click(screen.getByRole('button', { name: 'Terms' }))
    expect(await screen.findByRole('dialog')).toBeInTheDocument()
  })
})
