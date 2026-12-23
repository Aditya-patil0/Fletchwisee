import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import App from './App'
import { loadTheme } from './lib/theme'
import { API_USER, apiDashboard, apiJob } from './test/apiDashboard'

const topMatches = () => within(screen.getByRole('region', { name: 'Top matches' })).getAllByRole('article')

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
    expect(await screen.findByText(/Could not reach Fletchwisee/)).toBeInTheDocument()

    answers['/api/auth/google'] = () => Response.json(apiDashboard())
    await signIn()
    expect(await screen.findByLabelText('Full name')).toBeInTheDocument()
  })

  it('shows only a loading sign while a page of the app is reloaded', async () => {
    answers['/api/dashboard'] = () => Response.json(FINISHED)
    window.history.replaceState(null, '', '/dashboard/alerts')
    render(<App />)
    expect(screen.getByRole('status', { name: 'Loading' })).toBeInTheDocument()
    expect(screen.queryByText('Your next role,')).not.toBeInTheDocument()
    expect(await screen.findByRole('heading', { name: 'Alerts' })).toBeInTheDocument()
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
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(/^Good (morning|afternoon|evening), Asha$/)
    expect(topMatches()).toHaveLength(2)

    // No tab, search or filter needs another one.
    for (const tab of ['Jobs', 'Alerts', 'Plan', 'Profile']) {
      fireEvent.click(screen.getAllByRole('button', { name: tab })[0])
    }
    fireEvent.change(screen.getByLabelText('Search jobs'), { target: { value: 'stripe' } })
    expect(screen.getByText('Showing 1 of 2 jobs')).toBeInTheDocument()
    expect(calledUrls()).toEqual(['/api/dashboard'])
  })

  it('loads new jobs on request, and again when the user comes back after a while', async () => {
    answers['/api/dashboard'] = () => Response.json(FINISHED)
    render(<App />)
    await screen.findByRole('button', { name: 'Load new jobs' })
    expect(topMatches()).toHaveLength(2)

    const newer = { ...FINISHED, jobs: [apiJob({ id: 3, title: 'Platform Engineer' }), ...FINISHED.jobs] }
    answers['/api/dashboard'] = () => Response.json(newer)
    fireEvent.click(screen.getByRole('button', { name: 'Load new jobs' }))
    expect(await screen.findByText('1 new job.')).toBeInTheDocument()
    expect(topMatches()).toHaveLength(3)

    // Back on the tab soon after: no call. After more than two minutes: one call.
    const visible = () => document.dispatchEvent(new Event('visibilitychange'))
    visible()
    expect(calledUrls().filter((url) => url === '/api/dashboard')).toHaveLength(2)
    const now = Date.now()
    const clock = vi.spyOn(Date, 'now').mockReturnValue(now + 3 * 60_000)
    answers['/api/dashboard'] = () => Response.json({ ...newer, jobs: [apiJob({ id: 4, title: 'SRE' }), ...newer.jobs] })
    visible()
    await waitFor(() => expect(topMatches()).toHaveLength(4))
    clock.mockRestore()
  })

  it('loads more of the other jobs, and keeps them when the jobs are loaded again', async () => {
    window.history.replaceState(null, '', '/dashboard/jobs')
    const other = (id: number) => apiJob({ id, title: 'Designer', company: `Other ${id}`, matches: false })
    answers['/api/dashboard'] = () =>
      Response.json({
        ...FINISHED,
        jobs: [...FINISHED.jobs, { ...other(10), saved: true }],
        otherJobs: [{ ...other(10), saved: true }, other(11)],
        hasMoreOtherJobs: true,
      })
    answers['/api/jobs?matches=false&skip=2'] = () =>
      Response.json({ jobs: [other(11), other(12)], hasMore: false })
    render(<App />)
    const others = await screen.findByRole('region', { name: 'Beyond your search' })
    expect(within(others).getAllByRole('article')).toHaveLength(2)

    fireEvent.click(screen.getByRole('button', { name: 'Show more jobs' }))
    expect(await screen.findByRole('article', { name: /Other 12/ })).toBeInTheDocument()
    expect(within(others).getAllByRole('article')).toHaveLength(3)
    expect(screen.queryByRole('button', { name: 'Show more jobs' })).not.toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Load new jobs' }))
    expect(await screen.findByText('No new jobs since you opened the page.')).toBeInTheDocument()
    expect(within(others).getAllByRole('article')).toHaveLength(3)
  })

  it('says so when new jobs cannot be loaded, and keeps the ones it has', async () => {
    answers['/api/dashboard'] = () => Response.json(FINISHED)
    render(<App />)
    await screen.findByRole('button', { name: 'Load new jobs' })
    delete answers['/api/dashboard']
    fireEvent.click(screen.getByRole('button', { name: 'Load new jobs' }))
    expect(await screen.findByText(/Could not load new jobs/)).toBeInTheDocument()
    expect(topMatches()).toHaveLength(2)
  })

  it('opens the dashboard, not an onboarding step, for a user who finished onboarding before', async () => {
    window.history.replaceState(null, '', '/onboarding/personal')
    answers['/api/dashboard'] = () => Response.json(FINISHED)
    render(<App />)
    await screen.findByRole('button', { name: 'Load new jobs' })
    expect(topMatches()).toHaveLength(2)
    expect(window.location.pathname).toBe('/dashboard')
  })

  it('lets a Pro user choose more alert times and keeps what the API saved', async () => {
    window.history.replaceState(null, '', '/dashboard/alerts')
    const pro = { ...FINISHED, user: { ...FINISHED.user, plan: 'pro' }, alertSlots: ['morning'] }
    answers['/api/auth/google'] = () => Response.json(pro)
    answers['/api/me/details'] = (body) =>
      Response.json({ ...pro, alertSlots: JSON.parse(body!).alertSlots })
    render(<App />)
    await signIn()
    expect(await screen.findByText('1 of 3 chosen')).toBeInTheDocument()

    fireEvent.click(screen.getByRole('checkbox', { name: /Evening/ }))
    expect(await screen.findByText('2 of 3 chosen')).toBeInTheDocument()
    expect(lastBody()).toEqual({ alertSlots: ['morning', 'evening'] })
    expect(screen.getByRole('checkbox', { name: /Evening/ })).toBeChecked()
    expect(screen.getByText('Your alert times are saved.')).toBeInTheDocument()
  })

  it('asks for a Premium email now and shows why it was refused', async () => {
    window.history.replaceState(null, '', '/dashboard/alerts')
    const premium = {
      ...FINISHED,
      user: { ...FINISHED.user, plan: 'premium' },
      billing: {
        availablePlans: [],
        subscription: null,
        plans: [
          { code: 'free', name: 'Free', priceInr: 0, alertsPerDay: 1, jobsPerEmail: 3, onDemand: false },
          { code: 'pro', name: 'Pro', priceInr: 399, alertsPerDay: 3, jobsPerEmail: null, onDemand: false },
          { code: 'premium', name: 'Premium', priceInr: 799, alertsPerDay: 3, jobsPerEmail: null, onDemand: true },
        ],
      },
    }
    answers['/api/auth/google'] = () => Response.json(premium)
    answers['/api/me/alerts/now'] = () => Response.json({ message: 'We are looking for new jobs for you.' })
    render(<App />)
    await signIn()
    fireEvent.click(await screen.findByRole('button', { name: 'Send me new jobs now' }))
    expect(await screen.findByText('We are looking for new jobs for you.')).toBeInTheDocument()
    // Until the email is sent, Recent alerts says so and the button cannot be pressed again.
    expect(await screen.findByText(/Your on-demand email is on its way/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Send me new jobs now' })).toBeDisabled()
  })

  it('shows why an email now was refused, and keeps the button usable', async () => {
    window.history.replaceState(null, '', '/dashboard/alerts')
    const premium = {
      ...FINISHED,
      user: { ...FINISHED.user, plan: 'premium' },
      billing: {
        availablePlans: [],
        subscription: null,
        plans: [
          { code: 'free', name: 'Free', priceInr: 0, alertsPerDay: 1, jobsPerEmail: 3, onDemand: false },
          { code: 'pro', name: 'Pro', priceInr: 399, alertsPerDay: 3, jobsPerEmail: null, onDemand: false },
          { code: 'premium', name: 'Premium', priceInr: 799, alertsPerDay: 3, jobsPerEmail: null, onDemand: true },
        ],
      },
    }
    answers['/api/auth/google'] = () => Response.json(premium)
    answers['/api/me/alerts/now'] = () =>
      Response.json({ title: 'Your on-demand email is already on its way.' }, { status: 409 })
    render(<App />)
    await signIn()
    fireEvent.click(await screen.findByRole('button', { name: 'Send me new jobs now' }))
    expect(await screen.findByText('Your on-demand email is already on its way.')).toBeInTheDocument()
    expect(screen.queryByText(/Your on-demand email is on its way/)).not.toBeInTheDocument()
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

  it('has no way in without Google, not even in development', async () => {
    render(<App />)
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /sample user/i })).not.toBeInTheDocument()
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

  it('lets a paid plan be chosen in onboarding and opens its payment page at the end', async () => {
    const start = apiDashboard({ profile: PROFILE, billing: { availablePlans: ['pro', 'premium'], subscription: null } })
    storeDetails(start)
    window.history.replaceState(null, '', '/onboarding/personal')
    answers['/api/auth/google'] = () => Response.json(start)
    render(<App />)
    await signIn()
    await screen.findByLabelText('Full name')
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByRole('heading', { name: 'What roles are you looking for?' })
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByRole('heading', { name: /tell us what you're great at/i })
    fireEvent.click(screen.getByRole('button', { name: 'Next' }))
    await screen.findByRole('heading', { name: 'Pick how fast you want jobs, Asha' })

    fireEvent.click(screen.getByRole('button', { name: 'Choose Pro' }))
    expect(await screen.findByRole('heading', { name: 'Where should we reach you?' })).toBeInTheDocument()
    expect(sessionStorage.getItem('fletchwisee.planChoice')).toBe('pro') // kept if the page is reloaded

    fireEvent.click(screen.getByRole('button', { name: 'Finish setup' }))
    await screen.findByRole('heading', { name: /you're all set, asha!/i })
    expect(screen.getByText(/You get Free alerts until the payment goes through/)).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Continue to pay for Pro' }))

    expect(await screen.findByRole('heading', { name: 'Fletchwisee Pro' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/dashboard/plan')
    expect(sessionStorage.getItem('fletchwisee.planChoice')).toBeNull()
    // Nothing was paid, so the account is still on Free.
    expect(calledUrls()).not.toContain('/api/billing/subscribe')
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
    fireEvent.click(screen.getByRole('button', { name: 'Edit personal details' }))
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
    expect(await screen.findByText(/Could not reach Fletchwisee/)).toBeInTheDocument()
    expect(screen.getByRole('switch', { name: 'Job alerts' })).toBeChecked()
  })

  it('unsubscribes from the email link without signing in, after one click', async () => {
    window.history.replaceState(null, '', '/unsubscribe?token=abc')
    answers['/api/unsubscribe?token=abc'] = () => new Response(null, { status: 204 })
    render(<App />)
    expect(await screen.findByRole('heading', { name: 'Stop job alert emails?' })).toBeInTheDocument()
    // The token does not stay in the address. It is removed just after the first draw, so wait for it.
    await waitFor(() => expect(window.location.search).toBe(''))
    expect(calledUrls()).not.toContain('/api/unsubscribe?token=abc') // opening the page changes nothing

    fireEvent.click(screen.getByRole('button', { name: 'Unsubscribe' }))
    expect(await screen.findByRole('heading', { name: 'You are unsubscribed' })).toBeInTheDocument()
    const [, request] = fetchMock.mock.calls.find(([url]) => url === '/api/unsubscribe?token=abc')!
    expect(request?.method).toBe('POST')
    fireEvent.click(screen.getByRole('button', { name: 'Go to Fletchwisee' }))
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
  })

  it('asks why after unsubscribing, and can turn the alerts back on', async () => {
    window.history.replaceState(null, '', '/unsubscribe?token=abc')
    answers['/api/unsubscribe?token=abc'] = () => new Response(null, { status: 204 })
    answers['/api/unsubscribe/reason?token=abc'] = () => new Response(null, { status: 204 })
    answers['/api/unsubscribe/undo?token=abc'] = () => new Response(null, { status: 204 })
    render(<App />)
    fireEvent.click(await screen.findByRole('button', { name: 'Unsubscribe' }))
    expect(await screen.findByRole('group', { name: 'Why are you leaving? (optional)' })).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Send' })).toBeDisabled()

    fireEvent.click(screen.getByRole('radio', { name: 'Too many emails' }))
    fireEvent.change(screen.getByLabelText('Anything else?'), { target: { value: 'Weekly is enough' } })
    fireEvent.click(screen.getByRole('button', { name: 'Send' }))
    expect(await screen.findByRole('heading', { name: 'Thank you for telling us' })).toBeInTheDocument()
    const [, sent] = fetchMock.mock.calls.find(([url]) => url === '/api/unsubscribe/reason?token=abc')!
    expect(JSON.parse(String(sent?.body))).toEqual({ reason: 'too_many_emails', note: 'Weekly is enough' })
  })

  it('turns the alerts back on from the unsubscribe page', async () => {
    window.history.replaceState(null, '', '/unsubscribe?token=abc')
    answers['/api/unsubscribe?token=abc'] = () => new Response(null, { status: 204 })
    answers['/api/unsubscribe/undo?token=abc'] = () => new Response(null, { status: 204 })
    render(<App />)
    fireEvent.click(await screen.findByRole('button', { name: 'Unsubscribe' }))
    fireEvent.click(await screen.findByRole('button', { name: 'Turn alerts back on' }))
    expect(await screen.findByRole('heading', { name: 'Your alerts are on again' })).toBeInTheDocument()
    expect(calledUrls()).toContain('/api/unsubscribe/undo?token=abc')
  })

  it('explains an unsubscribe link that is not valid', async () => {
    window.history.replaceState(null, '', '/unsubscribe?token=forged')
    answers['/api/unsubscribe?token=forged'] = () =>
      Response.json({ title: 'This unsubscribe link is not valid.' }, { status: 400 })
    render(<App />)
    fireEvent.click(await screen.findByRole('button', { name: 'Unsubscribe' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('This unsubscribe link is not valid.')
  })

  it('opens each policy page from the footer, with its own address', async () => {
    render(<App />)
    fireEvent.click(await screen.findByRole('link', { name: 'Refunds' }))
    expect(screen.getByRole('heading', { name: 'Cancellation & Refund Policy' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/legal/refunds')

    fireEvent.click(within(screen.getByRole('navigation', { name: 'Policies' })).getByRole('link', { name: 'Contact us' }))
    expect(screen.getByRole('heading', { name: 'Contact us' })).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Back to Fletchwisee' }))
    expect(await screen.findByRole('button', { name: 'Continue with Google' })).toBeInTheDocument()
  })

  it('opens a policy page for a signed-in user too', async () => {
    window.history.replaceState(null, '', '/legal/privacy')
    answers['/api/dashboard'] = () => Response.json(FINISHED)
    render(<App />)
    expect(await screen.findByRole('heading', { name: 'Privacy Policy' })).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Back to Fletchwisee' }))
    expect(await screen.findByRole('heading', { level: 1 })).toHaveTextContent('Asha')
  })
})
