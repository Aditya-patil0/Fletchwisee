import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'
import { loadSampleAnswers } from './lib/onboarding'
import { loadTheme } from './lib/theme'
import { API_USER, apiDashboard, apiJob } from './test/apiDashboard'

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

const PROFILE = {
  fullName: 'Asha Rao',
  phone: '+919000000000',
  phoneCountry: 'IN',
  phoneOnWhatsApp: true,
  city: 'Pune',
  linkedinUrl: null,
  photo: null,
}

/** A user who finished onboarding. */
const FINISHED = apiDashboard({
  user: { ...API_USER, onboardingCompleted: true },
  profile: PROFILE,
  preferences: { primaryRole: 'Backend Engineer', secondaryRole: null, workModes: ['remote'], locations: [] },
  skills: {
    skills: ['React', 'Docker', 'SQL'],
    experience: '1–3 yrs',
    companyTypes: ['product', 'gcc'],
    dreamCompanies: [],
    qualification: 'B.Tech / B.E.',
  },
  jobs: [apiJob(), apiJob({ id: 2, title: 'API Engineer', company: 'Stripe', companyType: 'gcc' })],
})

/** A stand-in for the API. Each test can change what an address answers. */
const answers: Record<string, (body?: string) => Response> = {}
const fetchMock = vi.fn(async (url: string, init?: RequestInit) => {
  const answer = answers[url]
  if (!answer) throw new TypeError('Failed to fetch')
  return answer(init?.body as string)
})
const calledUrls = () => fetchMock.mock.calls.map(([url]) => url)
const lastBody = () => JSON.parse(fetchMock.mock.lastCall![1]!.body as string)

/** Makes `PUT /api/me/details` keep what it is sent, as the API does. */
function storeDetails(start = apiDashboard()) {
  let stored: Record<string, unknown> = start
  answers['/api/me/details'] = (body) => {
    const { alertSlots, ...parts } = JSON.parse(body!)
    stored = { ...stored, ...parts }
    if (alertSlots) stored.user = { ...API_USER, onboardingCompleted: true }
    return Response.json(stored)
  }
}

async function signIn() {
  fireEvent.click(await screen.findByRole('button', { name: 'Continue with Google' }))
}

describe('App', () => {
  beforeEach(() => {
    window.localStorage.clear()
    for (const url of Object.keys(answers)) delete answers[url]
    answers['/api/dashboard'] = () => new Response(null, { status: 401 })
    answers['/api/auth/google'] = () => Response.json(apiDashboard())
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

    answers['/api/auth/google'] = () => Response.json(apiDashboard())
    await signIn()
    expect(await screen.findByLabelText('Full name')).toBeInTheDocument()
  })

  it('keeps the user signed in after a reload, and continues where they stopped', async () => {
    answers['/api/dashboard'] = () => Response.json(apiDashboard({ profile: PROFILE }))
    render(<App />)
    expect(await screen.findByRole('heading', { name: 'What roles are you looking for?' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/onboarding/preferences')
    fireEvent.click(screen.getByRole('button', { name: 'Back' }))
    expect(await screen.findByLabelText('Mobile number')).toHaveValue('9000000000')
    expect(screen.queryByRole('heading', { name: 'Welcome' })).not.toBeInTheDocument()
  })

  it('opens the whole dashboard with a single call', async () => {
    answers['/api/dashboard'] = () => Response.json(FINISHED)
    render(<App />)
    expect(await screen.findByRole('button', { name: 'Light mode' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/dashboard')
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Asha – 2 jobs matched')

    // No tab, search or filter needs another one.
    for (const tab of ['Jobs', 'Alerts', 'Plan', 'Profile']) {
      fireEvent.click(screen.getAllByRole('button', { name: tab })[0])
    }
    fireEvent.change(screen.getByLabelText('Search jobs'), { target: { value: 'stripe' } })
    expect(screen.getByText('Showing 1 of 2 jobs')).toBeInTheDocument()
    expect(calledUrls()).toEqual(['/api/dashboard'])
  })

  it('opens the page in the address after sign-in, and follows the Back button', async () => {
    window.history.replaceState(null, '', '/dashboard/jobs')
    answers['/api/auth/google'] = () => Response.json(FINISHED)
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
    fireEvent.change(screen.getByLabelText('Mobile number'), { target: { value: '9000000000' } })
    fireEvent.change(screen.getByRole('combobox'), { target: { value: 'Pune' } })
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByRole('heading', { name: 'What roles are you looking for?' })).toBeInTheDocument()
    // Kept in this browser only, because there is no account.
    expect(loadSampleAnswers().profile?.city).toBe('Pune')
    expect(calledUrls()).not.toContain('/api/me/details')
    fireEvent.click(screen.getByRole('button', { name: 'Switch account' }))
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
  })

  it('moves through the onboarding steps and saves the answers', async () => {
    storeDetails()
    // Step 1 is already saved, so ask for it by address to start there.
    window.history.replaceState(null, '', '/onboarding/personal')
    answers['/api/auth/google'] = () => Response.json(apiDashboard({ profile: PROFILE }))
    render(<App />)
    await signIn()
    await screen.findByLabelText('Full name')

    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByRole('heading', { name: 'What roles are you looking for?' })).toBeInTheDocument()
    expect(lastBody()).toEqual({ profile: { ...PROFILE, linkedinUrl: '' } })
    // The current city is suggested as the first preferred location.
    expect(screen.getByRole('button', { name: 'Remove Pune' })).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByRole('heading', { name: /tell us what you're great at/i })).toBeInTheDocument()
    expect(lastBody()).toEqual({
      preferences: {
        primaryRole: 'Full Stack Engineer',
        secondaryRole: 'Backend Engineer',
        workModes: ['hybrid'],
        locations: ['Pune'],
      },
    })

    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    expect(await screen.findByRole('heading', { name: 'Pick how fast you want jobs, Asha' })).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Continue free' }))
    expect(await screen.findByRole('heading', { name: 'Where should we reach you?' })).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Finish setup' }))
    expect(await screen.findByRole('heading', { name: /you're all set, asha!/i })).toBeInTheDocument()
    expect(lastBody()).toEqual({ alertSlots: ['morning'] })
    // Signing in, and one call for each step with answers. The plan has nothing to save.
    expect(calledUrls()).toEqual([
      '/api/dashboard',
      '/api/auth/google',
      ...Array<string>(4).fill('/api/me/details'),
    ])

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
  })

  it('keeps the form open when saving fails', async () => {
    answers['/api/auth/google'] = () => Response.json(apiDashboard({ profile: PROFILE }))
    answers['/api/me/details'] = () => Response.json({ title: 'Choose another role.' }, { status: 400 })
    render(<App />)
    await signIn()
    fireEvent.click(await screen.findByRole('button', { name: 'Remote' }))
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    fireEvent.click(screen.getByRole('button', { name: 'Next' })) // a double click sends it once
    expect(await screen.findByText('Choose another role.')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'What roles are you looking for?' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Remote' })).toHaveAttribute('aria-pressed', 'true')
    expect(calledUrls().filter((url) => url === '/api/me/details')).toHaveLength(1)
  })

  it('saves dashboard changes, each with one call', async () => {
    answers['/api/dashboard'] = () => Response.json(FINISHED)
    storeDetails(FINISHED)
    const noContent = () => new Response(null, { status: 204 })
    answers['/api/me/alerts'] = noContent
    answers['/api/me/jobs/1'] = noContent
    answers['/api/me'] = noContent
    render(<App />)

    const job = within(await screen.findByRole('article', { name: /Acme/ }))
    fireEvent.click(job.getByRole('button', { name: 'Save job' }))
    fireEvent.click(job.getByRole('button', { name: 'Mark applied' }))
    expect(job.getByRole('button', { name: 'Applied' })).toBeInTheDocument()
    await waitFor(() => expect(lastBody()).toEqual({ saved: true, applied: true }))

    fireEvent.click(screen.getAllByRole('button', { name: 'Alerts' })[0])
    fireEvent.click(screen.getByRole('switch', { name: 'Job alerts' }))
    expect(screen.getByText('Paused')).toBeInTheDocument()
    await waitFor(() => expect(lastBody()).toEqual({ enabled: false }))

    fireEvent.click(screen.getAllByRole('button', { name: 'Profile' })[0])
    fireEvent.click(screen.getByRole('button', { name: /^Personal details/ }))
    fireEvent.change(screen.getByLabelText('Full name'), { target: { value: 'Asha Iyer' } })
    fireEvent.click(screen.getByRole('button', { name: 'Save' }))
    expect(await screen.findByRole('heading', { name: 'Asha Iyer' })).toBeInTheDocument()
    expect(lastBody().profile.fullName).toBe('Asha Iyer')
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(calledUrls()).toEqual([
      '/api/dashboard',
      '/api/me/jobs/1',
      '/api/me/jobs/1',
      '/api/me/alerts',
      '/api/me/details',
    ])

    // Deleting the account signs the user out. The sign-in screen is always dark.
    fireEvent.click(screen.getByRole('button', { name: 'Delete account' }))
    const dialog = screen.getByRole('dialog', { name: 'Delete your account?' })
    fireEvent.click(within(dialog).getByRole('button', { name: 'Delete account' }))
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
    expect(document.documentElement).toHaveClass('dark')
    expect(fetchMock.mock.lastCall).toMatchObject(['/api/me', { method: 'DELETE' }])
  })

  it('takes a change back when the API does not accept it', async () => {
    answers['/api/dashboard'] = () => Response.json(FINISHED)
    answers['/api/me/jobs/1'] = () =>
      Response.json({ title: 'This job is no longer available.' }, { status: 404 })
    render(<App />)
    const job = within(await screen.findByRole('article', { name: /Acme/ }))
    fireEvent.click(job.getByRole('button', { name: 'Save job' }))
    expect(job.getByRole('button', { name: 'Save job' })).toHaveAttribute('aria-pressed', 'true')
    expect(await screen.findByText('This job is no longer available.')).toBeInTheDocument()
    expect(job.getByRole('button', { name: 'Save job' })).toHaveAttribute('aria-pressed', 'false')

    fireEvent.click(screen.getAllByRole('button', { name: 'Alerts' })[0])
    fireEvent.click(screen.getByRole('switch', { name: 'Job alerts' }))
    expect(await screen.findByText(/Could not reach Fletchwise/)).toBeInTheDocument()
    expect(screen.getByRole('switch', { name: 'Job alerts' })).toBeChecked()
  })

  it('signs in with a username and password', async () => {
    answers['/api/auth/password/sign-in'] = () =>
      Response.json({ title: 'The email, username or password is not right.' }, { status: 401 })
    render(<App />)
    const submit = await screen.findByRole('button', { name: 'Sign in' })
    fireEvent.click(submit)
    expect(await screen.findByRole('alert')).toHaveTextContent('Enter your email or username')
    fireEvent.change(screen.getByLabelText('Email or username'), { target: { value: ' asha ' } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'Abcdef1!' } })
    fireEvent.click(submit)
    expect(await screen.findByText('The email, username or password is not right.')).toBeInTheDocument()

    answers['/api/auth/password/sign-in'] = () => Response.json(apiDashboard())
    fireEvent.click(submit)
    expect(await screen.findByLabelText('Full name')).toBeInTheDocument()
    const [, request] = fetchMock.mock.calls.find(([url]) => url === '/api/auth/password/sign-in')!
    expect(request?.body).toBe('{"login":"asha","password":"Abcdef1!"}')
  })

  it('emails a link to sign up without Google', async () => {
    answers['/api/auth/password/link'] = () => new Response(null, { status: 202 })
    render(<App />)
    fireEvent.click(await screen.findByRole('button', { name: 'Create an account' }))
    fireEvent.click(screen.getByRole('button', { name: 'Email me a link' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Enter a valid email address.')
    fireEvent.change(screen.getByLabelText('Email'), { target: { value: 'new@example.com' } })
    fireEvent.click(screen.getByRole('button', { name: 'Email me a link' }))
    expect(await screen.findByRole('heading', { name: 'Check your email' })).toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Back to sign-in' }))
    expect(await screen.findByRole('button', { name: 'Continue with Google' })).toBeInTheDocument()
  })

  it('creates the account on the page behind the link', async () => {
    window.history.replaceState(null, '', '/set-password#token=abc')
    answers['/api/auth/password/link/info'] = () =>
      Response.json({ email: 'user@example.com', isNewAccount: true, username: null })
    answers['/api/auth/password'] = () => Response.json(apiDashboard())
    render(<App />)
    expect(await screen.findByRole('heading', { name: 'Create your account' })).toBeInTheDocument()
    expect(screen.getByText('For user@example.com')).toBeInTheDocument()
    expect(window.location.hash).toBe('') // the token does not stay in the address
    fireEvent.change(screen.getByLabelText('Full name'), { target: { value: 'Asha Rao' } })
    fireEvent.change(screen.getByLabelText('Username'), { target: { value: 'asha' } })
    fireEvent.change(screen.getByLabelText('Password'), { target: { value: 'Abcdef1!' } })
    fireEvent.click(screen.getByRole('button', { name: 'Create account' }))

    expect(await screen.findByRole('heading', { name: 'First, a little about you' })).toBeInTheDocument()
    expect(window.location.pathname + window.location.hash).toBe('/onboarding/personal')
    const [, request] = fetchMock.mock.calls.find(([url]) => url === '/api/auth/password')!
    expect(JSON.parse(request!.body as string)).toMatchObject({ token: 'abc', username: 'asha', password: 'Abcdef1!' })
  })

  it('explains a link that has expired, also to someone who is signed in', async () => {
    window.history.replaceState(null, '', '/set-password#token=old')
    answers['/api/dashboard'] = () => Response.json(apiDashboard())
    answers['/api/auth/password/link/info'] = () =>
      Response.json({ title: 'This link has expired or was already used.' }, { status: 400 })
    render(<App />)
    expect(await screen.findByText('This link has expired or was already used.')).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Go to sign-in' }))
    expect(await screen.findByLabelText('Full name')).toBeInTheDocument()
  })

  it('offers a password once after the first Google sign-in', async () => {
    answers['/api/auth/google'] = () => 
      Response.json(apiDashboard({ user: { ...API_USER, username: null, hasPassword: false } }))
    const { unmount } = render(<App />)
    await signIn()
    expect(await screen.findByRole('heading', { name: 'Set a password' })).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Not now' }))
    expect(await screen.findByLabelText('Full name')).toBeInTheDocument()
    unmount()

    render(<App />)
    await signIn()
    expect(await screen.findByLabelText('Full name')).toBeInTheDocument()
    expect(screen.queryByRole('heading', { name: 'Set a password' })).not.toBeInTheDocument()
  })

  it('opens the terms dialog', async () => {
    render(<App />)
    fireEvent.click(screen.getByRole('button', { name: 'Terms' }))
    expect(await screen.findByRole('dialog')).toBeInTheDocument()
  })
})
