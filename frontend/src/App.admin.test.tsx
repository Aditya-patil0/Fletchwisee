import { fireEvent, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

// App decides once, when it loads, whether the admin dashboard exists, so load it fresh each time.
async function renderAppAtAdmin() {
  vi.resetModules()
  window.history.replaceState(null, '', '/#admin')
  const { default: App } = await import('./App')
  render(<App />)
}

describe('App: admin dashboard', () => {
  afterEach(() => {
    vi.unstubAllEnvs()
    window.localStorage.clear()
    window.history.replaceState(null, '', '/')
  })

  it('opens at #admin in development, and "User view" leaves it', async () => {
    await renderAppAtAdmin()
    fireEvent.click(await screen.findByRole('button', { name: 'User view' }, { timeout: 15000 }))
    expect(screen.getByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
    expect(window.location.hash).toBe('')
  }, 20000)

  it('does not exist in a production build', async () => {
    vi.stubEnv('DEV', false)
    await renderAppAtAdmin()
    expect(screen.getByRole('heading', { name: 'Welcome' })).toBeInTheDocument()
    expect(screen.queryByRole('navigation', { name: 'Admin' })).not.toBeInTheDocument()
  }, 20000)
})
