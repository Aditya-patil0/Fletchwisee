import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

const CLIENT_ID = '123.apps.googleusercontent.com'

async function loadModule(clientId: string) {
  vi.resetModules() // the client id is read once, when the module loads
  vi.stubEnv('VITE_GOOGLE_CLIENT_ID', clientId)
  return import('./google')
}

const getScript = () =>
  document.head.querySelector<HTMLScriptElement>('script[src^="https://accounts.google.com"]')

describe('Google sign-in button', () => {
  beforeEach(() => document.head.replaceChildren())

  afterEach(() => {
    vi.unstubAllEnvs()
    vi.unstubAllGlobals()
  })

  it.each([
    ['', false],
    ['dummy-google-client-id.apps.googleusercontent.com', false],
    [CLIENT_ID, true],
  ])('client id "%s": configured is %s', async (clientId, expected) => {
    expect((await loadModule(clientId)).isGoogleConfigured).toBe(expected)
  })

  it('sets up Google once and passes the token to the newest handler', async () => {
    const { renderGoogleButton } = await loadModule(CLIENT_ID)
    const initialize = vi.fn()
    const renderButton = vi.fn()
    vi.stubGlobal('google', { accounts: { id: { initialize, renderButton } } })
    const first = vi.fn()
    const second = vi.fn()
    const container = document.createElement('div')

    const drawn = [renderGoogleButton(container, first), renderGoogleButton(container, second)]
    getScript()!.onload!(new Event('load'))
    await Promise.all(drawn)

    expect(initialize).toHaveBeenCalledTimes(1)
    expect(initialize.mock.calls[0][0].client_id).toBe(CLIENT_ID)
    expect(renderButton).toHaveBeenCalledWith(container, expect.anything())
    initialize.mock.calls[0][0].callback({ credential: 'token' })
    expect(first).not.toHaveBeenCalled()
    expect(second).toHaveBeenCalledWith('token')
  })

  it('can try again after the script fails to load', async () => {
    const { renderGoogleButton } = await loadModule(CLIENT_ID)
    const attempt = renderGoogleButton(document.createElement('div'), vi.fn())
    getScript()!.dispatchEvent(new Event('error'))
    await expect(attempt).rejects.toThrow()
    expect(getScript()).toBeNull()

    void renderGoogleButton(document.createElement('div'), vi.fn())
    expect(getScript()).not.toBeNull()
  })

  it('clicking an official Google button proxy triggers the provider button', async () => {
    const { clickGoogleButton } = await loadModule(CLIENT_ID)
    const container = document.createElement('div')
    const providerButton = document.createElement('div')
    providerButton.setAttribute('role', 'button')
    providerButton.click = vi.fn()
    container.append(providerButton)

    clickGoogleButton(container)

    expect(providerButton.click).toHaveBeenCalledOnce()
  })
})
