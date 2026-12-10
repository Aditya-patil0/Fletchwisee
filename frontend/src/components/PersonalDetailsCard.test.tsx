import { useState } from 'react'
import { fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { PersonalDetailsCard, type UserProfileData } from './PersonalDetailsCard'

const VALID: UserProfileData = {
  fullName: 'Asha Rao',
  email: 'asha@example.com',
  authProvider: 'password',
  countryIso: 'IN',
  phoneNumber: '9000000000',
  city: 'Pune',
  isWhatsApp: true,
  linkedinUrl: '',
  photoDataUrl: null,
}

// The card's data lives in its parent, so the tests need a small stateful one.
function Harness({ initial, onComplete }: { initial: UserProfileData; onComplete: () => void }) {
  const [profile, setProfile] = useState(initial)
  return <PersonalDetailsCard profile={profile} onChange={setProfile} onComplete={onComplete} />
}

function setup(changes: Partial<UserProfileData> = {}) {
  const onComplete = vi.fn()
  render(<Harness initial={{ ...VALID, ...changes }} onComplete={onComplete} />)
  return onComplete
}

const submit = () => fireEvent.click(screen.getByRole('button', { name: /next/i }))

describe('PersonalDetailsCard', () => {
  beforeEach(() => {
    // City search calls outside services; tests must never reach the network.
    vi.stubGlobal('fetch', vi.fn().mockRejectedValue(new Error('offline')))
  })

  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('completes with valid details', () => {
    const onComplete = setup()
    submit()
    expect(onComplete).toHaveBeenCalledWith(VALID)
  })

  it('requires a name, mobile number and city', () => {
    const onComplete = setup({ fullName: ' ', phoneNumber: '', city: '' })
    submit()
    expect(screen.getByText('Please enter your full name.')).toBeInTheDocument()
    expect(screen.getByText('Enter a valid mobile number.')).toBeInTheDocument()
    expect(screen.getByText('Select or enter your current city.')).toBeInTheDocument()
    expect(onComplete).not.toHaveBeenCalled()
  })

  it('rejects a link that is not LinkedIn', () => {
    const onComplete = setup({ linkedinUrl: 'https://example.com/me' })
    submit()
    expect(screen.getByText('Enter a valid LinkedIn profile URL.')).toBeInTheDocument()
    expect(onComplete).not.toHaveBeenCalled()
  })

  it('clears an error once the field is edited', () => {
    setup({ fullName: '' })
    submit()
    fireEvent.change(screen.getByLabelText('Full name'), { target: { value: 'Asha' } })
    expect(screen.queryByText('Please enter your full name.')).not.toBeInTheDocument()
  })

  it('finds a city from the built-in list when the search services are down', async () => {
    setup({ city: '' })
    const city = screen.getByRole('combobox')
    fireEvent.focus(city)
    fireEvent.change(city, { target: { value: 'pune' } })
    await vi.waitFor(() => expect(fetch).toHaveBeenCalled())
    const option = (await screen.findAllByRole('option', { name: /pune/i }))[0]
    fireEvent.mouseDown(option)
    expect((city as HTMLInputElement).value).toMatch(/^Pune/)
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument()
  })
})
