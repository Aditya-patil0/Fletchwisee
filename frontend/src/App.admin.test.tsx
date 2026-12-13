import { fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { API_USER, apiDashboard } from './test/apiDashboard'
import { fakeAdminApi } from './test/apiAdmin'

const ADMIN = { ...API_USER, role: 'admin', onboardingCompleted: true }

/** Opens the app at `path`, signed in as `user`, with the admin API faked. */
async function renderAppAt(path: string, user: object | null) {
  // App and the admin view decide when they load whether the sample tabs exist, so load them fresh.
  vi.resetModules()
  const admin = fakeAdminApi()
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: string, init?: RequestInit) => {
      if (url === '/api/dashboard')
        return user ? Response.json(apiDashboard({ user })) : new Response(null, { status: 401 })
      return admin.fetch(url, init)
    })
  )
  window.history.replaceState(null, '', path)
  const { default: App } = await import('./App')
  render(<App />)
  return admin
}

describe('App: admin dashboard', () => {
  afterEach(() => {
    vi.unstubAllEnvs()
    vi.unstubAllGlobals()
    window.localStorage.clear()
  })

  it('opens at /admin for an admin, and "User view" leaves it', async () => {
    await renderAppAt('/admin', ADMIN)
    expect(await screen.findByRole('navigation', { name: 'Admin' }, { timeout: 15000 })).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'User view' }))
    // The sidebar is drawn twice, for wide and for narrow screens.
    expect(await screen.findAllByRole('button', { name: 'Admin' })).toHaveLength(2)
    expect(window.location.pathname).toBe('/dashboard')

    // The dashboard's Admin button leads back.
    fireEvent.click(screen.getAllByRole('button', { name: 'Admin' })[0])
    expect(await screen.findByRole('navigation', { name: 'Admin' })).toBeInTheDocument()
  }, 20000)

  it('opens a tab from its address', async () => {
    await renderAppAt('/admin/catalog?filter=failing', ADMIN)
    const tab = await screen.findByRole('button', { name: 'Catalog' }, { timeout: 15000 })
    expect(tab).toHaveAttribute('aria-current', 'page')
    expect(await screen.findByRole('button', { name: 'Edit Nexus' })).toBeInTheDocument()
    expect(screen.getAllByRole('row')).toHaveLength(2) // the header and the one failing company
  }, 20000)

  it('sends everyone else to their own pages', async () => {
    await renderAppAt('/admin', { ...ADMIN, role: 'user' })
    expect((await screen.findAllByRole('button', { name: 'Logout' }, { timeout: 15000 })).length).toBeGreaterThan(0)
    expect(window.location.pathname).toBe('/dashboard')
    expect(screen.queryByRole('navigation', { name: 'Admin' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Admin' })).not.toBeInTheDocument()
  }, 20000)

  it('asks a signed-out visitor to sign in first', async () => {
    await renderAppAt('/admin', null)
    expect(await screen.findByRole('heading', { name: 'Welcome' }, { timeout: 15000 })).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Admin' })).not.toBeInTheDocument()
  }, 20000)

  it('in a production build, has only the tabs that use the API', async () => {
    vi.stubEnv('DEV', false)
    await renderAppAt('/admin/insights', ADMIN)
    const nav = await screen.findByRole('navigation', { name: 'Admin' }, { timeout: 15000 })
    expect(screen.getByRole('button', { name: 'Health' })).toHaveAttribute('aria-current', 'page')
    expect(nav).toHaveTextContent('HealthCatalogUsersPlans & billingActivity log')
    expect(nav).not.toHaveTextContent('Insights')
    expect(screen.queryByRole('button', { name: /sample user/ })).not.toBeInTheDocument()
  }, 20000)
})
