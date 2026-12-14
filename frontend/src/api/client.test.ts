import { afterEach, describe, expect, it, vi } from 'vitest'
import { send } from './client'

function answer(response: Response) {
  vi.stubGlobal('fetch', vi.fn(async () => response))
}

describe('send', () => {
  afterEach(() => vi.unstubAllGlobals())

  it("shows the API's reason when Razorpay could not be reached", async () => {
    answer(Response.json({ title: 'We could not cancel your paid plan just now.' }, { status: 502 }))
    await expect(send('/api/me', { method: 'DELETE' })).rejects.toThrow('We could not cancel your paid plan just now.')
  })

  it('gives the general message for a 502 page from the proxy', async () => {
    answer(new Response('<html>Bad Gateway</html>', { status: 502 }))
    await expect(send('/api/me', { method: 'DELETE' })).rejects.toThrow('Something went wrong. Please try again.')
  })
})
