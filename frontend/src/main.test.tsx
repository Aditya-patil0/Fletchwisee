import { act, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import indexHtml from '../index.html?raw'

// Loads the real index.html, so a renamed or missing #root fails here
// instead of showing users a blank page.
function loadIndexHtml() {
  const page = new DOMParser().parseFromString(indexHtml, 'text/html')
  page.querySelectorAll('script').forEach((script) => script.remove())
  document.body.innerHTML = page.body.innerHTML
  return page
}

describe('app startup', () => {
  beforeEach(() => {
    vi.resetModules()
  })

  afterEach(() => {
    document.body.innerHTML = ''
  })

  // Loading the whole app can pass the default 5 s limit on a busy machine.
  it('mounts the app into the #root element of index.html', { timeout: 20_000 }, async () => {
    loadIndexHtml()
    await act(async () => {
      await import('./main.tsx')
    })

    const heading = await screen.findByRole('heading', { name: 'Welcome' })
    expect(document.getElementById('root')).toContainElement(heading)
  })

  it('sets the page title and language', () => {
    const page = loadIndexHtml()
    expect(page.title).toMatch(/^Fletchwisee/)
    expect(page.documentElement.lang).toBe('en')
  })
})
