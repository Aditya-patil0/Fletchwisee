import { fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

// App decides once, when it loads, whether the admin dashboard exists, so load it fresh each time.
async function renderAppAtAdmin(path = '/admin') {
  vi.resetModules()
  window.history.replaceState(null, '', path)
  const { default: App } = await import('./App')
  render(<App />)
}

describe('App: admin dashboard', () => {
  afterEach(() => {
    vi.unstubAllEnvs()
    window.localStorage.clear()
  })

  it('opens at /admin in development, and "User view" leaves it', async () => {
    await renderAppAtAdmin()
    fireEvent.click(await screen.findByRole('button', { name: 'User view' }, { timeout: 15000 }))
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
    expect(window.location.pathname).toBe('/')
  }, 20000)

  it('opens a tab from its address', async () => {
    await renderAppAtAdmin('/admin/catalog?filter=failing')
    const tab = await screen.findByRole('button', { name: 'Catalog' }, { timeout: 15000 })
    expect(tab).toHaveAttribute('aria-current', 'page')
    expect(screen.getAllByRole('row')).toHaveLength(3) // the header and two failing companies
  }, 20000)

  it('does not exist in a production build', async () => {
    vi.stubEnv('DEV', false)
    await renderAppAtAdmin()
    expect(await screen.findByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /sample user/ })).not.toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Admin' })).not.toBeInTheDocument()
  }, 20000)
})
