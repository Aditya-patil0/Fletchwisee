import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

async function loadModule(clientId: string) {
  vi.resetModules()
  vi.stubEnv('VITE_APPLE_CLIENT_ID', clientId)
  return import('./apple')
}

describe('Apple sign-in', () => {
  beforeEach(() => document.head.replaceChildren())

  afterEach(() => {
    vi.unstubAllEnvs()
    vi.unstubAllGlobals()
  })

  it.each([
    ['', false],
    ['dummy-com.example.app', false],
    ['com.yourcompany.fletchwise', false],
    ['com.example.app', true],
  ])('client id "%s": configured is %s', async (clientId, expected) => {
    expect((await loadModule(clientId)).isAppleConfigured).toBe(expected)
  })

  it('initializes Apple and returns the identity token and name', async () => {
    const { signInWithApple } = await loadModule('com.example.fletchwise')
    const init = vi.fn()
    const signIn = vi.fn().mockResolvedValue({
      authorization: { id_token: 'apple-token' },
      user: { name: { firstName: 'Asha', lastName: 'Patil' } },
    })
    vi.stubGlobal('AppleID', { auth: { init, signIn } })

    const started = signInWithApple()
    const script = document.head.querySelector<HTMLScriptElement>('script[src*="appleid.cdn-apple.com"]')
    script!.onload!(new Event('load'))

    await expect(started).resolves.toEqual({
      identityToken: 'apple-token',
      name: 'Asha Patil',
    })
    expect(init).toHaveBeenCalledWith(expect.objectContaining({
      clientId: 'com.example.fletchwise',
      scope: 'name email',
      usePopup: true,
    }))
  })
})
