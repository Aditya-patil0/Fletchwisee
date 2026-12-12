import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { navigate } from '../lib/navigation'
import { apiCompany, apiHealth, apiRun, fakeAdminApi } from '../test/apiAdmin'
import AdminDashboardView from './AdminDashboardView'

let api: ReturnType<typeof fakeAdminApi>

function renderAdmin(path = '/admin', options?: Parameters<typeof fakeAdminApi>[0]) {
  api = fakeAdminApi(options)
  vi.stubGlobal('fetch', api.fetch)
  window.history.replaceState(null, '', path)
  const props = { onToggleTheme: vi.fn(), onExit: vi.fn(), onNotify: vi.fn() }
  render(<AdminDashboardView theme="dark" {...props} />)
  return props
}

const click = (name: string | RegExp) => fireEvent.click(screen.getByRole('button', { name }))
const type = (label: string, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } })
const rows = () => within(screen.getByRole('table')).getAllByRole('row').slice(1)
const rowNames = () => rows().map((row) => within(row).getAllByRole('cell')[0].textContent)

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
      expect(screen.getByRole('region', { name: 'Plan split' })).toHaveTextContent('Free 7')
      const emails = screen.getByRole('region', { name: 'Emails' })
      expect(emails).toHaveTextContent('5 sent')
      expect(emails).toHaveTextContent('1 failed · 2 waiting · today')
      expect(screen.getByRole('region', { name: 'Last fetch run' })).toHaveTextContent('Morning · Partial')
      expect(screen.getByText('1 issue')).toBeInTheDocument()
      expect(screen.getByText(/Nexus failed 6 fetches in a row/)).toBeInTheDocument()
      expect(screen.getByText('Added a company (company 1)')).toBeInTheDocument()
      expect(api.state.calls).toEqual(['GET /api/admin/health?days=1'])
    })

    it('loads the chosen period', async () => {
      renderAdmin()
      await screen.findByRole('region', { name: 'Emails' })
      type('Period', 'Last 30 days')
      await waitFor(() => expect(api.state.calls).toContain('GET /api/admin/health?days=30'))
      expect(await screen.findByText(/last 30 days/)).toBeInTheDocument()
    })

    it('shows the errors of a fetch run', async () => {
      renderAdmin()
      fireEvent.click(await screen.findByRole('button', { name: 'View the run of today, morning' }))
      expect(screen.getByRole('dialog', { name: 'Today, morning run' })).toHaveTextContent(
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
        .toEqual({ name: 'Stripe', slug: 'stripe', companyTypeId: 4, website: null, isActive: true })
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
    expect(screen.getByText(/Billing is coming soon/)).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Premium' })).toHaveTextContent('₹1,000')
    await waitFor(() => expect(screen.getByRole('region', { name: 'Free' })).toHaveTextContent('Users7'))
  })

  it('opens the sample tabs in development, labelled as such', async () => {
    renderAdmin('/admin/users')
    expect(await screen.findByText(/Sample data · changes are not saved/)).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Users' })).toHaveAttribute('aria-current', 'page')
    act(() => navigate('/admin'))
    await screen.findByRole('region', { name: 'Total users' })
    expect(screen.queryByText(/Sample data/)).not.toBeInTheDocument()
  })

  it('has buttons for the theme and for leaving', () => {
    const { onToggleTheme, onExit } = renderAdmin()
    click('Light mode')
    expect(onToggleTheme).toHaveBeenCalledWith('light')
    click('User view')
    expect(onExit).toHaveBeenCalled()
  })
})
