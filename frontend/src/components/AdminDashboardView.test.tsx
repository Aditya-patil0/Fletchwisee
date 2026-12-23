import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { apiActivity, apiCompany, apiHealth, apiJobSearch, apiRun, apiUser, fakeAdminApi } from '../test/apiAdmin'
import AdminDashboardView from './AdminDashboardView'

let api: ReturnType<typeof fakeAdminApi>

function renderAdmin(path = '/admin', options?: Parameters<typeof fakeAdminApi>[0], currentUserId?: string) {
  api = fakeAdminApi(options)
  vi.stubGlobal('fetch', api.fetch)
  window.history.replaceState(null, '', path)
  const props = { onToggleTheme: vi.fn(), onExit: vi.fn(), onNotify: vi.fn() }
  render(<AdminDashboardView theme="dark" currentUserId={currentUserId} {...props} />)
  return props
}

const click = (name: string | RegExp) => fireEvent.click(screen.getByRole('button', { name }))
const type = (label: string, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } })
const rows = () => within(screen.getByRole('table')).getAllByRole('row').slice(1)
const rowNames = () => rows().map((row) => within(row).getAllByRole('cell')[0].textContent)

/** Types a code into the confirmation dialog and presses Confirm. */
async function enterCode(code: string) {
  const dialog = await screen.findByRole('dialog')
  const field = await within(dialog).findByLabelText('Code')
  await waitFor(() => expect(field).toBeEnabled())
  fireEvent.change(field, { target: { value: code } })
  fireEvent.click(within(dialog).getByRole('button', { name: 'Confirm' }))
}

/** Opens the catalog and waits for the first page of companies. */
async function openCompanies(path = '/admin/catalog') {
  renderAdmin(path)
  await screen.findAllByRole('button', { name: /^Edit / })
}

describe('AdminDashboardView', () => {
  beforeEach(() => {
    vi.useFakeTimers({ shouldAdvanceTime: true })
  })
  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  describe('health', () => {
    it('shows the counts, the runs and what needs attention from the API', async () => {
      renderAdmin()
      expect(await screen.findByRole('region', { name: 'Total users' })).toHaveTextContent('9')
      expect(screen.getByRole('region', { name: 'Total users' })).toHaveTextContent('6 getting alerts · 2 in onboarding')
      expect(screen.getByRole('region', { name: 'Paid users' })).toHaveTextContent('2 Pro · 0 Premium')
      expect(screen.getByRole('region', { name: 'Users by plan' })).toHaveTextContent('Free778%Pro222%')
      const emails = screen.getByRole('region', { name: 'Emails' })
      expect(emails).toHaveTextContent('5 sent')
      expect(emails).toHaveTextContent('1 failed · 2 waiting · today')
      expect(screen.getByRole('region', { name: 'Last fetch run' })).toHaveTextContent('Morning · Partial')
      expect(screen.getByText('1 issue')).toBeInTheDocument()
      expect(screen.getByText(/Nexus failed 6 fetches in a row/)).toBeInTheDocument()
      expect(screen.getByText('Added company Acme Cloud')).toBeInTheDocument()
      expect(screen.getByRole('region', { name: 'Alerts emailed' })).toHaveTextContent('The morning fetch did not run')
      expect(await screen.findByRole('region', { name: 'New users per day, last 30 days' })).toBeInTheDocument()
      expect([...api.state.calls].sort()).toEqual(['GET /api/admin/health?days=1', 'GET /api/admin/insights?days=30'])

      fireEvent.click(screen.getByRole('button', { name: 'Alerts: 1 thing needs attention' }))
      expect(screen.getByRole('region', { name: 'Alerts' })).toHaveTextContent(/Nexus failed 6 fetches in a row/)
    })

    it('loads the chosen period', async () => {
      renderAdmin()
      await screen.findByRole('region', { name: 'Emails' })
      type('Period', 'Last 30 days')
      await waitFor(() => expect(api.state.calls).toContain('GET /api/admin/health?days=30'))
      expect(await screen.findByText(/waiting · last 30 days/)).toBeInTheDocument()
    })

    it('shows the errors of a fetch run', async () => {
      renderAdmin()
      // "Today" or the date: the run started an hour ago, which is yesterday just after midnight.
      fireEvent.click(await screen.findByRole('button', { name: /^View the run of .+, morning$/ }))
      expect(screen.getByRole('dialog', { name: /, morning run$/ })).toHaveTextContent(
        'Nexus: Greenhouse returned 404'
      )
    })

    it('says when all is well and nothing has run yet', async () => {
      renderAdmin('/admin', {
        health: apiHealth({ attention: [], lastRun: null, recentRuns: [], recentActivity: [] }),
      })
      expect(await screen.findByText('All clear')).toBeInTheDocument()
      expect(screen.getByRole('region', { name: 'Last fetch run' })).toHaveTextContent('No fetch run yet')
      expect(screen.getByText('No changes yet.')).toBeInTheDocument()
    })

    it('links a failed run in the attention list to its details', async () => {
      const run = apiRun({ id: 7, status: 'failed', errorSummary: 'All companies failed' })
      renderAdmin('/admin', {
        health: apiHealth({
          lastRun: run,
          recentRuns: [run],
          attention: [
            { kind: 'fetch-run-failed', severity: 'error', message: 'The last fetch run failed.', entityType: 'fetch_run', entityId: '7' },
          ],
        }),
      })
      fireEvent.click(await screen.findByRole('button', { name: 'View the fetch run' }))
      expect(screen.getByRole('dialog')).toHaveTextContent('All companies failed')
    })

    it('runs the slot of a failed run again, and shows why the API refused', async () => {
      const run = apiRun({ id: 7, status: 'failed', errorSummary: 'All companies failed' })
      const { onNotify } = renderAdmin('/admin', { health: apiHealth({ lastRun: run, recentRuns: [run] }) })
      api.state.fetchRefusal = 'A fetch is running now. Try again when it has finished.'
      fireEvent.click(await screen.findByRole('button', { name: /View the run of/ }))
      fireEvent.click(screen.getByRole('button', { name: 'Run the morning fetch again' }))
      expect(await within(screen.getByRole('dialog')).findByRole('alert')).toHaveTextContent('A fetch is running now.')

      api.state.fetchRefusal = null
      fireEvent.click(screen.getByRole('button', { name: 'Run the morning fetch again' }))
      await waitFor(() => expect(onNotify).toHaveBeenCalledWith('The morning fetch has started.'))
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
      expect(api.state.calls).toContain('POST /api/admin/fetch-runs')
    })

    it('offers to run again only for a failed run', async () => {
      renderAdmin('/admin')
      fireEvent.click((await screen.findAllByRole('button', { name: /View the run of/ }))[0])
      expect(screen.queryByRole('button', { name: /fetch again/ })).not.toBeInTheDocument()
    })

    it('opens the failing companies', async () => {
      renderAdmin()
      fireEvent.click(await screen.findByRole('button', { name: 'Open failing companies' }))
      await waitFor(() => expect(rowNames()).toEqual(['Nexus']))
      expect(screen.getByRole('button', { name: 'Failing' })).toHaveAttribute('aria-pressed', 'true')
      expect(api.state.calls).toContain('GET /api/admin/companies?page=1&pageSize=10&failing=true')
    })

    it('shows why the report could not be loaded', async () => {
      vi.stubGlobal('fetch', vi.fn(async () => Response.json({ title: 'Forbidden' }, { status: 403 })))
      window.history.replaceState(null, '', '/admin')
      render(<AdminDashboardView theme="dark" onToggleTheme={vi.fn()} onExit={vi.fn()} onNotify={vi.fn()} />)
      expect(await screen.findByRole('alert')).toHaveTextContent('Forbidden')
    })
  })

  describe('companies', () => {
    it('lists them with their type and fetch status, and filters on the server', async () => {
      await openCompanies()
      expect(rowNames()).toEqual(['Acme Cloud', 'Beta Labs', 'Nexus'])
      expect(rows()[0]).toHaveTextContent('Product-based')
      expect(rows()[0]).toHaveTextContent('2h ago')
      expect(rows()[2]).toHaveTextContent('failed 6×')

      click('Startup')
      await waitFor(() => expect(rowNames()).toEqual(['Beta Labs']))
      click('Inactive')
      await waitFor(() => expect(api.state.calls.at(-1)).toContain('active=false'))
      click('GCC')
      expect(await screen.findByText('No companies match.')).toBeInTheDocument()
    })

    it('searches after a short pause, from the first page', async () => {
      await openCompanies()
      type('Search companies', 'nex')
      expect(rowNames()).toHaveLength(3) // not yet
      await act(() => vi.advanceTimersByTimeAsync(300))
      await waitFor(() => expect(rowNames()).toEqual(['Nexus']))
      expect(api.state.calls.filter((call) => call.includes('search=nex'))).toHaveLength(1)
    })

    it('pages through many companies', async () => {
      const companies = Array.from({ length: 12 }, (_, i) =>
        apiCompany({ id: i + 1, name: `Company ${String(i + 1).padStart(2, '0')}`, slug: `c${i}` })
      )
      renderAdmin('/admin/catalog', { companies })
      expect(await screen.findByText('Showing 1–10 of 12 companies')).toBeInTheDocument()
      click('Next page')
      expect(await screen.findByText('Showing 11–12 of 12 companies')).toBeInTheDocument()
      expect(rowNames()).toEqual(['Company 11', 'Company 12'])
    })

    it('checks a new company, shows the API refusing a duplicate, then adds it', async () => {
      const { onNotify } = renderAdmin('/admin/catalog')
      await screen.findAllByRole('button', { name: /^Edit / })
      click('Add company')
      click('Save')
      expect(screen.getByText('Enter the company name.')).toBeInTheDocument()

      type('Company name', 'acme cloud')
      type('Greenhouse board slug', 'Has Space')
      type('Website (optional)', 'example.com')
      click('Save')
      expect(screen.getByText(/lower case letters, numbers/)).toBeInTheDocument()
      expect(screen.getByText('Enter a full address, starting with https://')).toBeInTheDocument()

      type('Greenhouse board slug', ' Stripe ')
      type('Website (optional)', '')
      click('Check board')
      expect(await screen.findByText('Found on Greenhouse, with 728 open jobs.')).toBeInTheDocument()
      fireEvent.change(screen.getByLabelText('Company type'), { target: { value: '4' } })
      click('Save')
      expect(await screen.findByText('A company with this name already exists.')).toBeInTheDocument()

      type('Company name', 'Stripe')
      click('Save')
      await waitFor(() => expect(onNotify).toHaveBeenCalledWith('Stripe is added.'))
      const row = await screen.findByRole('row', { name: /Stripe/ })
      expect(row).toHaveTextContent('stripe')
      expect(row).toHaveTextContent('GCC')
      expect(row).toHaveTextContent('Not yet')
      expect(JSON.parse(api.fetch.mock.calls.find(([, init]) => init?.method === 'POST' && init.body?.toString().includes('Stripe'))![1]!.body as string))
        .toEqual({ name: 'Stripe', slug: 'stripe', companyTypeId: 4, website: null, isActive: true, atsType: 'greenhouse', host: null, site: null })
    })

    it('asks for host, tenant and site of a Workday board', async () => {
      const { onNotify } = renderAdmin('/admin/catalog')
      await screen.findAllByRole('button', { name: /^Edit / })
      click('Add company')
      type('Company name', 'NVIDIA')
      type('Job board', 'workday')
      expect(screen.queryByLabelText('Greenhouse board slug')).not.toBeInTheDocument()
      type('Workday host', 'example.com')
      type('Workday tenant', 'NVIDIA')
      click('Check board')
      expect(screen.getByText('Enter the host, like acme.wd5.myworkdayjobs.com')).toBeInTheDocument()
      expect(screen.getByText(/Enter the site/)).toBeInTheDocument()

      type('Workday host', 'NVIDIA.wd5.myworkdayjobs.com')
      type('Workday site', ' NVIDIAExternalCareerSite ')
      click('Check board')
      expect(await screen.findByText('Not found on Workday: Not found')).toBeInTheDocument()
      click('Save')
      await waitFor(() => expect(onNotify).toHaveBeenCalledWith('NVIDIA is added.'))
      expect(api.state.companies.find((c) => c.name === 'NVIDIA')).toMatchObject({
        atsType: 'workday',
        slug: 'nvidia',
        host: 'nvidia.wd5.myworkdayjobs.com',
        site: 'NVIDIAExternalCareerSite',
      })
      expect(await screen.findByRole('row', { name: /NVIDIA/ })).toHaveTextContent('nvidia / NVIDIAExternalCareerSite Workday')
    })

    it('keeps the capital letters of a Lever slug and checks it on Lever', async () => {
      renderAdmin('/admin/catalog')
      await screen.findAllByRole('button', { name: /^Edit / })
      click('Add company')
      type('Company name', 'Lever Co')
      type('Job board', 'lever')
      type('Lever board slug', 'LeverCo')
      click('Check board')
      expect(await screen.findByText('Not found on Lever: Not found')).toBeInTheDocument()
      const check = api.fetch.mock.calls.find(([url]) => String(url).endsWith('/check-slug'))!
      expect(JSON.parse(check[1]!.body as string)).toEqual({ atsType: 'lever', slug: 'LeverCo', host: null, site: null })
    })

    it('stops fetching a company with the switch', async () => {
      await openCompanies()
      fireEvent.click(screen.getByRole('switch', { name: 'Fetch jobs from Acme Cloud' }))
      await waitFor(() =>
        expect(screen.getByRole('switch', { name: 'Fetch jobs from Acme Cloud' })).toHaveAttribute('aria-checked', 'false')
      )
      expect(api.state.calls).toContain('PUT /api/admin/companies/1')
    })

    it('resets the failures of a company', async () => {
      await openCompanies()
      click('Edit Nexus')
      expect(screen.getByText('Failed 6 times in a row')).toBeInTheDocument()
      expect(screen.getAllByText('Greenhouse returned 404').length).toBeGreaterThan(0)
      click('Reset the count, the cause is fixed')
      await waitFor(() => expect(rows()[2]).not.toHaveTextContent('failed 6×'))
      expect(api.state.calls).toContain('POST /api/admin/companies/3/reset-failures')
    })

    it('deletes a company only after asking', async () => {
      await openCompanies()
      click('Edit Beta Labs')
      click('Delete')
      const dialog = screen.getByRole('dialog', { name: 'Delete Beta Labs?' })
      expect(dialog).toHaveTextContent('cannot be undone')
      fireEvent.click(within(dialog).getByRole('button', { name: 'Delete company' }))
      await waitFor(() => expect(rowNames()).toEqual(['Acme Cloud', 'Nexus']))
      expect(api.state.calls).toContain('DELETE /api/admin/companies/2?confirm=true')
    })

    it('moves focus into the edit form and back', async () => {
      await openCompanies()
      const edit = screen.getByRole('button', { name: 'Edit Acme Cloud' })
      edit.focus()
      fireEvent.click(edit)
      expect(screen.getByRole('heading', { name: 'Edit company' })).toHaveFocus()
      expect(screen.getByLabelText('Company name')).toHaveValue('Acme Cloud')
      click('Cancel')
      expect(edit).toHaveFocus()
    })
  })

  describe('roles', () => {
    async function openRoles() {
      const props = renderAdmin('/admin/catalog')
      click('Roles')
      await screen.findByRole('button', { name: 'Edit QA Engineer' })
      return props
    }

    it('lists the roles with their followers and recent matches', async () => {
      await openRoles()
      const role = screen.getByRole('button', { name: 'Edit Backend Engineer' })
      expect(role).toHaveTextContent('backend · back end')
      expect(role).toHaveTextContent('7 jobs in 24 h')
      expect(role).toHaveTextContent('3 followers')
    })

    it('saves new keywords and reports the rebuilt matches', async () => {
      const { onNotify } = await openRoles()
      click('Edit QA Engineer')
      type('Title keywords', ' , ')
      click('Save')
      expect(screen.getByText('Enter at least one keyword.')).toBeInTheDocument()
      type('Title keywords', 'SDET, tester, sdet')
      fireEvent.click(screen.getByRole('switch', { name: 'Active' }))
      click('Save')
      await waitFor(() =>
        expect(onNotify).toHaveBeenCalledWith(
          'QA Engineer is saved. Matches of recent jobs rebuilt: 2 added, 0 removed.'
        )
      )
      expect(screen.getByText('sdet · tester')).toBeInTheDocument()
      expect(screen.getByText('Inactive')).toBeInTheDocument()
    })

    it('adds a role, and shows the API refusing a duplicate name', async () => {
      const { onNotify } = await openRoles()
      click('Add role')
      type('Role name', 'backend engineer')
      type('Title keywords', 'rust')
      click('Save')
      expect(await screen.findByText('A role with this name already exists.')).toBeInTheDocument()
      type('Role name', 'Rust Engineer')
      click('Save')
      await waitFor(() => expect(onNotify).toHaveBeenCalledWith(expect.stringMatching(/^Rust Engineer is added/)))
      expect(await screen.findByRole('button', { name: 'Edit Rust Engineer' })).toBeInTheDocument()
    })

    it('matches recent jobs again', async () => {
      const { onNotify } = await openRoles()
      click('Edit Backend Engineer')
      click('Match recent jobs again')
      await waitFor(() =>
        expect(onNotify).toHaveBeenCalledWith(
          'Backend Engineer: Matches of recent jobs rebuilt: 4 added, 1 removed.'
        )
      )
    })

    it('deletes a role after asking, and explains why a followed role stays', async () => {
      const { onNotify } = await openRoles()
      click('Edit Backend Engineer')
      click('Delete')
      click('Delete for good')
      expect(await screen.findByText('3 users follow this role. Deactivate it instead.')).toBeInTheDocument()

      click('Cancel')
      click('Edit QA Engineer')
      click('Delete')
      click('Delete for good')
      await waitFor(() => expect(onNotify).toHaveBeenCalledWith('QA Engineer is deleted.'))
      expect(screen.queryByRole('button', { name: 'Edit QA Engineer' })).not.toBeInTheDocument()
    })
  })

  it('shows the plans with the number of users from the API', async () => {
    renderAdmin('/admin/billing')
    expect(screen.getByRole('region', { name: 'Premium' })).toHaveTextContent('₹799')
    await waitFor(() => expect(screen.getByRole('region', { name: 'Free' })).toHaveTextContent('Users7'))
  })

  it('shows where each payment goes, with GST, the Razorpay fee and what is kept', async () => {
    renderAdmin('/admin/billing')
    const split = await screen.findByRole('region', { name: 'Where each payment goes' })
    await waitFor(() => expect(within(split).getAllByRole('row')).toHaveLength(3))
    const [, pro, premium] = within(split).getAllByRole('row')
    expect(pro).toHaveTextContent('Pro, monthly₹399₹338.14₹30.43₹30.43₹4₹334.14')
    expect(premium).toHaveTextContent('Premium, yearly₹7,990₹6,771.19₹609.41₹609.40₹4₹6,767.19')
    expect(split).toHaveTextContent('GST is charged only once the business has a GSTIN')
  })

  it('lists payments newest first and filters the ones to review on the server', async () => {
    renderAdmin('/admin/billing')
    const payments = await screen.findByRole('region', { name: 'Payments' })
    await waitFor(() => expect(within(payments).getAllByRole('listitem')).toHaveLength(2))
    const [paid, review] = within(payments).getAllByRole('listitem')
    expect(paid).toHaveTextContent('Priya Sharma')
    expect(paid).toHaveTextContent('priya@example.com · pro plan · pay_1')
    expect(paid).toHaveTextContent('₹399')
    expect(review).toHaveTextContent('Not matched to a userTo review')
    expect(review).toHaveTextContent('stranger@example.com · pay_2')
    expect(payments).toHaveTextContent('Showing 1–2 of 2 payments')

    click('To review')
    await waitFor(() => expect(within(payments).getAllByRole('listitem')).toHaveLength(1))
    expect(api.state.calls).toContain('GET /api/admin/payments?status=review&page=1&pageSize=20')
  })

  describe('limits', () => {
    it('shows the current limits, saves a change and tells the admin', async () => {
      const props = renderAdmin('/admin/limits')
      expect(await screen.findByLabelText('Dream companies')).toHaveValue('20')
      expect(screen.getByLabelText('Fewest top skills')).toHaveValue('3')
      expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled()

      type('Dream companies', '35')
      type('Most cities', '4')
      click('Save')

      await waitFor(() => expect(props.onNotify).toHaveBeenCalledWith('Profile limits saved'))
      expect(api.state.limits).toEqual({ skillsMin: 3, skillsMax: 6, locationsMax: 4, dreamCompaniesMax: 35 })
      expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled()
    })

    it('checks each value against its range before it asks the API', async () => {
      renderAdmin('/admin/limits')
      await screen.findByLabelText('Dream companies')

      type('Dream companies', '101')
      expect(screen.getByText('Enter a whole number from 1 to 100.')).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Save' })).toBeDisabled()
      type('Dream companies', 'many')
      expect(screen.getByLabelText('Dream companies')).toHaveAttribute('aria-invalid', 'true')

      type('Dream companies', '20')
      type('Fewest top skills', '8')
      expect(screen.getByText('This cannot be less than the fewest skills.')).toBeInTheDocument()
      expect(api.state.limits.skillsMin).toBe(3)
    })

    it('goes back to the defaults on request and shows the reason when the API refuses', async () => {
      renderAdmin('/admin/limits')
      await screen.findByLabelText('Dream companies')
      type('Dream companies', '50')
      click('Use the defaults')
      expect(screen.getByLabelText('Dream companies')).toHaveValue('20')

      type('Dream companies', '50')
      api.state.limitsRefusal = 'Most dream companies must be between 1 and 100.'
      click('Save')
      expect(await screen.findByRole('alert')).toHaveTextContent('must be between 1 and 100')
      expect(screen.getByLabelText('Dream companies')).toHaveValue('50')
    })
  })

  describe('job search APIs', () => {
    const card = (name: string) => within(screen.getByRole('article', { name }))

    it('opens under Settings, and still from the old address', async () => {
      renderAdmin('/admin/settings')
      expect(screen.getByRole('heading', { name: 'Settings' })).toBeInTheDocument()
      expect(await screen.findByRole('article', { name: 'Adzuna' })).toBeInTheDocument()
      expect(await screen.findByLabelText('Dream companies')).toBeInTheDocument()
    })

    it('shows for each API whether it has a key and how its last run went', async () => {
      renderAdmin('/admin/settings')
      await screen.findByRole('article', { name: 'Adzuna' })
      expect(card('Adzuna').getByText(/No key yet, so it is not used/)).toBeInTheDocument()
      expect(card('Google Jobs').getByLabelText('SerpApi key')).toHaveAttribute('placeholder', 'Saved, ends in ab12')
      expect(card('Google Jobs').getByText(/Failed 2 times in a row. Google Jobs \(SerpApi\) answered 401/)).toBeInTheDocument()
      // Greenhouse has a switch, but no key.
      expect(card('Greenhouse').getByRole('switch')).toBeChecked()
      expect(card('Greenhouse').queryByRole('textbox')).not.toBeInTheDocument()
      expect(card('Adzuna').getByLabelText('Searches per run')).toHaveAttribute('title', expect.stringMatching(/75 searches a day \(3 runs\).*All 16 searches take 1 run\./))
      for (const board of ['Lever', 'Ashby', 'SmartRecruiters', 'Workday'])
        expect(card(board).getByRole('switch', { name: `Use ${board}` })).toBeChecked()
      expect(card('Workday').getByText('1 open job')).toBeInTheDocument()
    })

    it('shows the calls of the month and warns when the estimate is over the limit', async () => {
      const props = renderAdmin('/admin/settings')
      await screen.findByRole('article', { name: 'Adzuna' })
      const adzuna = card('Adzuna')
      expect(adzuna.getByText('1,240 of 2,500 this month')).toBeInTheDocument()
      expect(adzuna.getByText('Estimate 2,250')).toHaveAttribute('title', '25 × 3 runs × 30 days')
      expect(adzuna.queryByRole('note')).not.toBeInTheDocument()
      expect(adzuna.getByRole('button', { name: 'Use the defaults of Adzuna' })).toBeDisabled()

      fireEvent.change(adzuna.getByLabelText('Searches per run'), { target: { value: '40' } })
      expect(adzuna.getByText('Estimate 3,600')).toBeInTheDocument()
      expect(adzuna.getByRole('note')).toHaveTextContent('Over the monthly limit')
      fireEvent.change(adzuna.getByLabelText('Monthly limit'), { target: { value: '0' } })
      expect(adzuna.getByText('Enter a whole number from 1 to 1000000.')).toBeInTheDocument()
      expect(adzuna.getByRole('button', { name: 'Save Adzuna' })).toBeDisabled()

      fireEvent.change(adzuna.getByLabelText('Monthly limit'), { target: { value: '' } })
      expect(adzuna.queryByRole('note')).not.toBeInTheDocument()
      click('Save Adzuna')
      await waitFor(() => expect(props.onNotify).toHaveBeenCalledWith('Adzuna is saved.'))
      expect(api.state.jobSearch.apis[0]).toMatchObject({ callsPerRun: 40, monthlyLimit: null })
      expect(adzuna.getByText('1,240 this month, no limit')).toBeInTheDocument()

      click('Use the defaults of Adzuna')
      expect(adzuna.getByLabelText('Searches per run')).toHaveValue('25')
      expect(adzuna.getByLabelText('Monthly limit')).toHaveValue('2500')
      click('Save Adzuna')
      await waitFor(() => expect(api.state.jobSearch.apis[0]).toMatchObject({ callsPerRun: 25, monthlyLimit: 2500 }))
    })

    it('says that an API stopped at its monthly limit', async () => {
      const jobSearch = apiJobSearch()
      jobSearch.apis[1] = { ...jobSearch.apis[1], callsThisMonth: 250, lastStatus: 'limit', lastError: 'Monthly limit reached', consecutiveFailures: 0 }
      renderAdmin('/admin/settings', { jobSearch })
      await screen.findByRole('article', { name: 'Google Jobs' })
      expect(card('Google Jobs').getByText('250 of 250 this month')).toBeInTheDocument()
      expect(card('Google Jobs').getByText('Monthly limit reached')).toBeInTheDocument()
    })

    it('uses Bright Data with a key only, and its zone can be left empty', async () => {
      const props = renderAdmin('/admin/settings')
      await screen.findByRole('article', { name: 'Bright Data' })
      const bright = card('Bright Data')
      expect(bright.getByLabelText('Zone (optional)')).toHaveAttribute('placeholder', 'serp_api1')
      expect(bright.getByText('Estimate 4,950')).toBeInTheDocument()
      fireEvent.change(bright.getByLabelText('Bright Data API key'), { target: { value: '0123456789abcdef9f3c' } })
      click('Save Bright Data')
      await waitFor(() => expect(props.onNotify).toHaveBeenCalledWith('Bright Data is saved.'))
      click('Test Bright Data')
      expect(await bright.findByText(/It works: 50 jobs/)).toBeInTheDocument()
      expect(bright.getByText('1,241 of 5,000 this month')).toBeInTheDocument()
    })

    it('saves the keys, hides them while typing and empties the fields', async () => {
      const props = renderAdmin('/admin/settings')
      await screen.findByRole('article', { name: 'Adzuna' })
      const key = card('Adzuna').getByLabelText('App key')
      expect(key).toHaveAttribute('type', 'password')
      expect(card('Adzuna').getByRole('button', { name: 'Test Adzuna' })).toBeDisabled()

      type('App id', 'my-app-id')
      type('App key', '0123456789abcdef9f3c')
      click('Save Adzuna')

      await waitFor(() => expect(props.onNotify).toHaveBeenCalledWith('Adzuna is saved.'))
      expect(api.state.jobSearch.apis[0].apiKey).toMatchObject({ isSet: true, ending: '9f3c' })
      expect(card('Adzuna').getByLabelText('App key')).toHaveValue('')
      expect(card('Adzuna').getByLabelText('App key')).toHaveAttribute('placeholder', 'Saved, ends in 9f3c')

      click('Test Adzuna')
      expect(await card('Adzuna').findByText(/It works: 50 jobs.*41 of them match a role/)).toBeInTheDocument()

      click('Remove the keys of Adzuna')
      await waitFor(() => expect(api.state.jobSearch.apis[0].apiKey?.isSet).toBe(false))
      expect(api.state.jobSearch.apis[0].appId?.isSet).toBe(false)
    })

    it('shows the keys for the emailed code, to edit, copy and hide', async () => {
      const writeText = vi.fn().mockResolvedValue(undefined)
      vi.stubGlobal('navigator', Object.assign(Object.create(navigator), { clipboard: { writeText } }))
      const props = renderAdmin('/admin/settings')
      await screen.findByRole('article', { name: 'Google Jobs' })
      const key = () => card('Google Jobs').getByLabelText('SerpApi key')

      click('View and edit keys')
      const code = await screen.findByLabelText('Code from the email')
      expect(screen.getByText(/Sent to owner@example.com/)).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Show keys' })).toBeDisabled()
      fireEvent.change(code, { target: { value: '111111' } })
      click('Show keys')
      expect(await screen.findByRole('alert')).toHaveTextContent('That code is not right.')
      expect(key()).toHaveValue('')

      fireEvent.change(code, { target: { value: '123 456' } })
      click('Show keys')
      await waitFor(() => expect(key()).toHaveValue('serp-key-0123456789-ab12'))
      expect(key()).toHaveAttribute('type', 'text')
      expect(card('Google Jobs').getByRole('button', { name: 'Save Google Jobs' })).toBeDisabled()
      click('Copy all keys')
      await waitFor(() => expect(props.onNotify).toHaveBeenCalledWith('The keys are copied.'))
      expect(writeText).toHaveBeenCalledWith('Google Jobs\nSerpApi key: serp-key-0123456789-ab12')

      fireEvent.change(key(), { target: { value: 'another-key-0123456789-cd34' } })
      click('Save Google Jobs')
      await waitFor(() => expect(props.onNotify).toHaveBeenCalledWith('Google Jobs is saved.'))
      expect(api.state.jobSearch.apis[1].apiKey?.ending).toBe('cd34')
      expect(key()).toHaveValue('another-key-0123456789-cd34')

      click('Hide keys')
      expect(key()).toHaveValue('')
      expect(key()).toHaveAttribute('type', 'password')
      expect(key()).toHaveAttribute('placeholder', 'Saved, ends in cd34')
    })

    it('says why no code was sent', async () => {
      renderAdmin('/admin/settings')
      await screen.findByRole('article', { name: 'Adzuna' })
      api.state.keyCodeRefusal = 'The code could not be emailed.'
      click('View and edit keys')
      expect(await screen.findByRole('alert')).toHaveTextContent('The code could not be emailed.')
      expect(screen.queryByLabelText('Code from the email')).not.toBeInTheDocument()
    })

    it('shows why a test failed', async () => {
      renderAdmin('/admin/settings')
      await screen.findByRole('article', { name: 'Google Jobs' })
      api.state.jobApiTest = { works: false, search: 'x', jobs: 0, matching: 0, error: 'The limit of the account is reached', callsThisMonth: 3 }
      click('Test Google Jobs')
      expect(await card('Google Jobs').findByRole('alert')).toHaveTextContent('The limit of the account is reached')
    })

    it('switches an API off at once and changes the searches per run', async () => {
      const props = renderAdmin('/admin/settings')
      await screen.findByRole('article', { name: 'Greenhouse' })
      fireEvent.click(screen.getByRole('switch', { name: 'Use Greenhouse' }))
      await waitFor(() => expect(props.onNotify).toHaveBeenCalledWith('Greenhouse is off.'))
      expect(api.state.jobSearch.apis[3].isEnabled).toBe(false)

      const calls = card('Google Jobs').getByLabelText('Searches per run')
      fireEvent.change(calls, { target: { value: '0' } })
      expect(card('Google Jobs').getByText('Enter a whole number from 1 to 100.')).toBeInTheDocument()
      expect(card('Google Jobs').getByRole('button', { name: 'Save Google Jobs' })).toBeDisabled()
      fireEvent.change(calls, { target: { value: '5' } })
      click('Save Google Jobs')
      await waitFor(() => expect(api.state.jobSearch.apis[1].callsPerRun).toBe(5))
      // The saved key was not touched.
      expect(api.state.jobSearch.apis[1].apiKey?.ending).toBe('ab12')
    })

    it('edits what is searched as tags and country chips', async () => {
      const props = renderAdmin('/admin/settings')
      const words = await screen.findByRole('group', { name: 'Search words' })
      expect(within(words).getByText('software developer')).toBeInTheDocument()
      expect(within(words).getByText('data analyst')).toBeInTheDocument()
      expect(screen.getByText(/2 words × 2 countries = 4 searches/)).toBeInTheDocument()

      const countries = screen.getByRole('group', { name: 'Countries (Adzuna)' })
      fireEvent.click(within(countries).getByRole('button', { name: 'in' }))
      fireEvent.click(within(countries).getByRole('button', { name: 'us' }))
      expect(screen.getByText('Enter at least one country.')).toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Save search' })).toBeDisabled()
      fireEvent.click(within(countries).getByRole('button', { name: 'in' }))

      fireEvent.click(within(words).getByRole('button', { name: 'Remove software developer' }))
      fireEvent.click(within(words).getByRole('button', { name: 'Remove data analyst' }))
      const add = within(words).getByLabelText('Add to Search words')
      fireEvent.change(add, { target: { value: 'ai engineer, business analyst ' } })
      fireEvent.keyDown(add, { key: 'Enter' })
      type('Close a job after (days)', '21')
      click('Save search')
      await waitFor(() => expect(props.onNotify).toHaveBeenCalledWith('The job search is saved.'))
      expect(api.state.jobSearch.settings).toMatchObject({
        searchTerms: ['ai engineer', 'business analyst'],
        countries: ['in'],
        keepDays: 21,
      })

      click('Use the default search')
      expect(within(screen.getByRole('group', { name: 'Search words' })).getByText('data analyst')).toBeInTheDocument()
      api.state.jobSearchRefusal = 'Enter at least one country.'
      click('Save search')
      expect(await screen.findByRole('alert')).toHaveTextContent('Enter at least one country.')
    })
  })

  it('separates the companies the job APIs brought, which have no board to edit', async () => {
    renderAdmin('/admin/catalog', {
      companies: [
        apiCompany(),
        apiCompany({ id: 2, name: 'Found Ltd', slug: 'found', isFromApi: true, atsType: 'api', companyTypeId: 5, companyType: 'Other', lastFetchedAt: null, lastFetchStatus: null }),
      ],
    })
    await screen.findByText('Acme Cloud')
    click('From job APIs')
    await waitFor(() => expect(screen.queryByText('Acme Cloud')).not.toBeInTheDocument())
    expect(screen.getByText('From a job API')).toBeInTheDocument()

    click('Edit Found Ltd')
    expect(screen.queryByLabelText('Greenhouse board slug')).not.toBeInTheDocument()
    fireEvent.change(screen.getByLabelText('Company type'), { target: { value: '3' } })
    click('Save')
    await waitFor(() => expect(api.state.companies.find((c) => c.id === 2)?.companyTypeId).toBe(3))
    expect(api.state.companies.find((c) => c.id === 2)).toMatchObject({ atsType: 'api', slug: 'found' })

    click('Edit Found Ltd')
    type('Job board', 'ashby')
    expect(screen.getByLabelText('Ashby board slug')).toHaveValue('')
    type('Ashby board slug', 'Found')
    click('Save')
    await waitFor(() =>
      expect(api.state.companies.find((c) => c.id === 2)).toMatchObject({ atsType: 'ashby', slug: 'Found', isFromApi: false })
    )
  })

  it('says when there are no payments yet', async () => {
    renderAdmin('/admin/billing', { payments: [] })
    expect(await screen.findByText('No payments yet.')).toBeInTheDocument()
  })

  describe('users', () => {
    it('lists users with their status, and filters on the server', async () => {
      renderAdmin('/admin/users')
      await screen.findByRole('button', { name: 'Priya Sharma' })
      expect(rows().map((row) => within(row).getByText(/@example.com/).textContent)).toEqual([
        'priya@example.com',
        'meera@example.com',
        'rohan@example.com',
      ])
      expect(rows()[2]).toHaveTextContent('Active · Admin · 2 failed')
      click('Onboarding')
      await waitFor(() => expect(rows()).toHaveLength(1))
      expect(api.state.calls.at(-1)).toContain('status=onboarding')
      click('Admins')
      await waitFor(() => expect(api.state.calls.at(-1)).toContain('admin=true'))
      click('Free')
      await waitFor(() => expect(api.state.calls.at(-1)).toContain('plan=free'))
    })

    it('opens the users with a failed email from Health', async () => {
      renderAdmin('/admin', {
        health: apiHealth({
          attention: [{ kind: 'emails-failed', severity: 'warning', message: '2 email(s) failed in the last 1 days.', entityType: null, entityId: null }],
        }),
      })
      fireEvent.click(await screen.findByRole('button', { name: 'Open users with a failed email' }))
      await waitFor(() => expect(rows()).toHaveLength(1))
      expect(rows()[0]).toHaveTextContent('rohan@example.com')
      expect(screen.getByRole('button', { name: 'Failed email' })).toHaveAttribute('aria-pressed', 'true')
    })

    it('shows the details, without a phone number', async () => {
      renderAdmin('/admin/users')
      fireEvent.click(await screen.findByRole('button', { name: 'Priya Sharma' }))
      const panel = await screen.findByRole('complementary', { name: 'Priya Sharma' })
      await waitFor(() => expect(panel).toHaveTextContent('Backend Engineer, Full Stack Engineer'))
      expect(panel).not.toHaveTextContent('Made with a password') // signs in with Google
      expect(panel).toHaveTextContent('7:30 AM, 6:30 PM')
      expect(panel).toHaveTextContent('Mailbox unavailable')
      expect(panel).not.toHaveTextContent(/phone/i)
    })

    it('sends a failed email again, and only a failed one', async () => {
      const { onNotify } = renderAdmin('/admin/users')
      fireEvent.click(await screen.findByRole('button', { name: 'Priya Sharma' }))
      const panel = await screen.findByRole('complementary', { name: 'Priya Sharma' })
      fireEvent.click(await within(panel).findByRole('button', { name: 'Send the morning email again' }))
      await waitFor(() => expect(onNotify).toHaveBeenCalledWith('The morning email will be prepared and sent within a few minutes.'))
      expect(api.state.calls).toContain('POST /api/admin/emails/2/resend')
      expect(within(panel).queryByRole('button', { name: 'Send the evening email again' })).not.toBeInTheDocument()
    })

    it('explains an account made when passwords existed', async () => {
      renderAdmin('/admin/users', { users: [apiUser({ usesGoogle: false })] })
      fireEvent.click(await screen.findByRole('button', { name: 'Priya Sharma' }))
      const panel = await screen.findByRole('complementary', { name: 'Priya Sharma' })
      expect(await within(panel).findByText(/Made with a password, which no longer exists/)).toBeInTheDocument()
    })

    it('downloads all users as Excel after the emailed code, with the chosen columns', async () => {
      const createObjectURL = vi.fn(() => 'blob:users')
      vi.stubGlobal('URL', Object.assign(URL, { createObjectURL, revokeObjectURL: vi.fn() }))
      const props = renderAdmin('/admin/users')
      fireEvent.click(await screen.findByRole('button', { name: 'Download all users' }))
      const dialog = screen.getByRole('dialog', { name: 'Download all users' })
      fireEvent.click(within(dialog).getByRole('checkbox', { name: 'Feedback' }))
      fireEvent.click(within(dialog).getByRole('button', { name: 'Download Excel' }))

      const confirm = await screen.findByRole('dialog', { name: 'Confirm: Download all users' })
      const field = await within(confirm).findByLabelText('Code')
      await waitFor(() => expect(field).toBeEnabled())
      fireEvent.change(field, { target: { value: '123456' } })
      fireEvent.click(within(confirm).getByRole('button', { name: 'Confirm' }))

      await waitFor(() => expect(props.onNotify).toHaveBeenCalledWith('The users file is downloaded.'))
      expect(api.state.otp.asked).toEqual(['users_export'])
      expect(api.state.exports).toEqual(['mobile,plan,dates,preferences,alerts,unsubscribe'])
      expect(createObjectURL).toHaveBeenCalled()
    })

    it('changes the plan and admin access, and disables only after asking', async () => {
      const { onNotify } = renderAdmin('/admin/users')
      fireEvent.click(await screen.findByRole('button', { name: 'Priya Sharma' }))
      const panel = await screen.findByRole('complementary', { name: 'Priya Sharma' })
      await within(panel).findByText('Preferences')

      fireEvent.change(within(panel).getByLabelText(/^Plan/), { target: { value: 'free' } })
      await waitFor(() => expect(onNotify).toHaveBeenCalledWith('Priya Sharma is on Free now.'))
      expect(panel).toHaveTextContent('6:30 PM (off)')
      expect(rows()[0]).toHaveTextContent('Free')

      fireEvent.click(within(panel).getByRole('button', { name: 'Make admin' }))
      await enterCode('123456')
      await waitFor(() => expect(onNotify).toHaveBeenCalledWith('Priya Sharma is an admin now.'))

      fireEvent.click(within(panel).getByRole('button', { name: 'Disable user' }))
      expect(panel).toHaveTextContent('A paid plan stops renewing')
      expect(api.state.calls.filter((call) => call.startsWith('PUT'))).toHaveLength(2)
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable for sure' }))
      await enterCode('123456')
      await waitFor(() => expect(rows()[0]).toHaveTextContent('Disabled'))
      expect(within(panel).getByRole('button', { name: 'Enable user' })).toBeInTheDocument()
    })

    it('needs an emailed code to disable or remove admin, one flag for each', async () => {
      renderAdmin('/admin/users', { users: [apiUser({ isAdmin: true })] })
      fireEvent.click(await screen.findByRole('button', { name: 'Priya Sharma' }))
      const panel = await screen.findByRole('complementary', { name: 'Priya Sharma' })
      await within(panel).findByText('Preferences')
      const puts = () => api.state.calls.filter((call) => call.startsWith('PUT')).length

      // Cancelling changes nothing.
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable user' }))
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable for sure' }))
      const dialog = await screen.findByRole('dialog', { name: 'Confirm: Disable this user' })
      // The code is asked for when the dialog opens, so the address shows once the API has answered.
      expect(await within(dialog).findByText(/r\*{5}@example\.com/)).toBeInTheDocument()
      fireEvent.click(within(dialog).getByRole('button', { name: 'Cancel' }))
      await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
      expect(puts()).toBe(0)

      // A wrong code is said so and the dialog stays; the right one does it.
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable user' }))
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable for sure' }))
      await enterCode('000000')
      expect(await screen.findByRole('alert')).toHaveTextContent('That code is not right. 4 tries left.')
      expect(puts()).toBe(0)
      await enterCode('123456')
      await waitFor(() => expect(rows()[0]).toHaveTextContent('Disabled'))
      expect(api.state.otp.asked).toEqual(['user_disable', 'user_disable'])

      // Enabling needs no code. Disabling again within the window does not ask again.
      fireEvent.click(within(panel).getByRole('button', { name: 'Enable user' }))
      await waitFor(() => expect(rows()[0]).not.toHaveTextContent('Disabled'))
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable user' }))
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable for sure' }))
      await waitFor(() => expect(rows()[0]).toHaveTextContent('Disabled'))
      expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

      // Removing admin is another flag, so it asks.
      fireEvent.click(within(panel).getByRole('button', { name: 'Remove admin' }))
      await screen.findByRole('dialog', { name: 'Confirm: Remove admin access' })
      await enterCode('123456')
      await waitFor(() => expect(api.state.otp.asked).toEqual(['user_disable', 'user_disable', 'admin_remove']))
      await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    })

    it('needs an emailed code to make someone an admin, with a flag of its own', async () => {
      renderAdmin('/admin/users', { users: [apiUser({ isAdmin: false })] })
      fireEvent.click(await screen.findByRole('button', { name: 'Priya Sharma' }))
      const panel = await screen.findByRole('complementary', { name: 'Priya Sharma' })
      await within(panel).findByText('Preferences')

      fireEvent.click(within(panel).getByRole('button', { name: 'Make admin' }))
      await screen.findByRole('dialog', { name: 'Confirm: Make this user an admin' })
      await enterCode('000000')
      expect(await screen.findByRole('alert')).toHaveTextContent('That code is not right')
      expect(api.state.calls.filter((call) => call.startsWith('PUT'))).toHaveLength(0)
      await enterCode('123456')
      await waitFor(() => expect(within(panel).getByRole('button', { name: 'Remove admin' })).toBeInTheDocument())
      expect(api.state.otp.asked).toEqual(['admin_grant'])
      expect(api.state.otp.unlocked).toEqual(new Set(['admin_grant']))
    })

    it('says so when the code could not be emailed', async () => {
      renderAdmin('/admin/users')
      api.state.otp.sendRefusal = 'The code could not be emailed.'
      fireEvent.click(await screen.findByRole('button', { name: 'Priya Sharma' }))
      const panel = await screen.findByRole('complementary', { name: 'Priya Sharma' })
      await within(panel).findByText('Preferences')
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable user' }))
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable for sure' }))
      expect(await screen.findByRole('alert')).toHaveTextContent('The code could not be emailed.')
      expect(screen.getByRole('button', { name: 'Confirm' })).toBeDisabled()
    })

    it('switches off the buttons that would lock the signed-in admin out', async () => {
      renderAdmin('/admin/users', { users: [apiUser({ id: 'me', fullName: 'Rohan Verma', isAdmin: true }), apiUser({ id: 'u2', fullName: 'Priya Sharma', isAdmin: true })] }, 'me')
      fireEvent.click(await screen.findByRole('button', { name: 'Rohan Verma' }))
      const panel = await screen.findByRole('complementary', { name: 'Rohan Verma' })
      await within(panel).findByText('Preferences')
      expect(panel).toHaveTextContent('You cannot remove your own admin access or disable yourself')
      expect(within(panel).getByRole('button', { name: 'Remove admin' })).toBeDisabled()
      expect(within(panel).getByRole('button', { name: 'Disable user' })).toBeDisabled()
      fireEvent.click(within(panel).getByRole('button', { name: 'Disable user' }))
      expect(within(panel).queryByRole('button', { name: 'Disable for sure' })).not.toBeInTheDocument()
      expect(api.state.calls.filter((call) => call.startsWith('PUT'))).toHaveLength(0)

      // Another admin's row keeps working.
      fireEvent.click(screen.getByRole('button', { name: 'Priya Sharma' }))
      const other = await screen.findByRole('complementary', { name: 'Priya Sharma' })
      await within(other).findByText('Preferences')
      expect(within(other).getByRole('button', { name: 'Remove admin' })).toBeEnabled()
      expect(within(other).getByRole('button', { name: 'Disable user' })).toBeEnabled()
      expect(other).not.toHaveTextContent('You cannot remove your own admin access')
    })

    it('shows why the API refused a change', async () => {
      renderAdmin('/admin/users')
      fireEvent.click(await screen.findByRole('button', { name: 'Rohan Verma' }))
      const panel = await screen.findByRole('complementary', { name: 'Rohan Verma' })
      fireEvent.click(await within(panel).findByRole('button', { name: 'Remove admin' }))
      await enterCode('123456') // the API refuses after the code, as the code does not change the rule
      expect(await within(panel).findByRole('alert')).toHaveTextContent('Admin__Emails')
    })
  })

  describe('activity log', () => {
    it('names what changed, and shows the fields that changed', async () => {
      renderAdmin('/admin/activity')
      expect(await screen.findByText('Changed the plan of Priya Sharma to pro')).toBeInTheDocument()
      expect(screen.getByText('Edited role QA Engineer')).toBeInTheDocument()
      fireEvent.click(screen.getByRole('button', { name: /Edited company Acme Cloud/ }))
      const table = screen.getByRole('table')
      expect(table).toHaveTextContent('nameAcmeAcme Cloud')
      expect(table).not.toHaveTextContent('atsSlug') // unchanged

      fireEvent.click(screen.getByRole('button', { name: /Edited role QA Engineer/ }))
      expect(screen.getByRole('table')).toHaveTextContent('titleKeywordsqaqa, tester')
    })

    it('filters by kind and pages through the log', async () => {
      const activity = Array.from({ length: 25 }, (_, i) =>
        apiActivity({ id: 25 - i, entityName: `Company ${25 - i}` })
      )
      renderAdmin('/admin/activity', { activity })
      expect(await screen.findByText('Showing 1–20 of 25 changes')).toBeInTheDocument()
      click('Next page')
      expect(await screen.findByText('Edited company Company 1')).toBeInTheDocument()
      const filters = screen.getByRole('group', { name: 'Filter activity' })
      fireEvent.click(within(filters).getByRole('button', { name: 'Users' }))
      expect(await screen.findByText('No changes yet.')).toBeInTheDocument()
      expect(api.state.calls.at(-1)).toBe('GET /api/admin/activity?entityType=user&page=1&pageSize=20')
    })
  })

  describe('insights', () => {
    it('shows the figures of the API for the chosen period', async () => {
      renderAdmin('/admin/insights')
      expect(screen.getByRole('button', { name: 'Insights' })).toHaveAttribute('aria-current', 'page')
      const delivered = await screen.findByRole('region', { name: 'Emails delivered' })
      expect(delivered).toHaveTextContent('95%')
      expect(screen.getByRole('region', { name: 'Bounced or spam' })).toHaveTextContent('1 bounced, 0 marked as spam')
      expect(screen.getByRole('region', { name: 'Average send delay' })).toHaveTextContent('42 s')
      expect(screen.getByRole('region', { name: 'Successful fetch runs' })).toHaveTextContent('13 of 14')
      expect(screen.getByRole('region', { name: 'Revenue' })).toHaveTextContent('₹399')
      expect(screen.getByRole('region', { name: 'Paid users' })).toHaveTextContent('4')
      expect(screen.getByRole('region', { name: 'Payments to review' })).toHaveTextContent('1')
      expect(screen.getByText('Backend Engineer')).toBeInTheDocument()
      expect(screen.getByText('Stripe')).toBeInTheDocument()
      expect(screen.queryByText(/Sample data/)).not.toBeInTheDocument()
      expect(api.state.calls).toContain('GET /api/admin/insights?days=14')

      fireEvent.change(screen.getByLabelText('Period'), { target: { value: 'Last 7 days' } })
      await waitFor(() => expect(screen.getByRole('region', { name: 'Successful fetch runs' })).toHaveTextContent('6 of 7'))
      expect(api.state.calls.at(-1)).toBe('GET /api/admin/insights?days=7')
    })

    it('counts on-demand emails in their own column, so the table adds up to the total', async () => {
      renderAdmin('/admin/insights')
      await screen.findByRole('region', { name: 'Emails delivered' })
      fireEvent.click(screen.getByRole('button', { name: 'Show emails sent as a table' }))
      const table = screen.getByRole('columnheader', { name: 'On demand' }).closest('table')!
      // The last day: 2 morning, none in the afternoon or evening, 1 on demand, 3 in all.
      const lastDay = within(table).getAllByRole('row').at(-1)!
      expect(within(lastDay).getAllByRole('cell').map((cell) => cell.textContent)).toEqual(['2', '0', '0', '1', '3'])
    })

    it('shows the reason when the insights cannot be loaded', async () => {
      renderAdmin('/admin/insights')
      vi.stubGlobal('fetch', async () => Response.json({ title: 'Insights are down' }, { status: 500 }))
      fireEvent.change(screen.getByLabelText('Period'), { target: { value: 'Last 30 days' } })
      expect(await screen.findByRole('alert')).toBeInTheDocument()
    })
  })

  it('has buttons for the theme and for leaving', () => {
    const { onToggleTheme, onExit } = renderAdmin()
    click('Light mode')
    expect(onToggleTheme).toHaveBeenCalledWith('light')
    click('User view')
    expect(onExit).toHaveBeenCalled()
  })
})
