import { describe, expect, it } from 'vitest'
import { splitPhone } from './phone'

describe('splitPhone', () => {
  it.each([
    ['+91 98490 12345', 'IN', 'IN', '9849012345'],
    ['+919849012345', 'US', 'IN', '9849012345'],
    ['0091 98490 12345', 'IN', 'IN', '9849012345'],
    ['919849012345', 'IN', 'IN', '9849012345'],
    ['+44 7700 900123', 'IN', 'GB', '7700900123'],
    ['+1 647 555 0192', 'CA', 'CA', '6475550192'],
    ['+880 1711 123456', 'IN', 'BD', '1711123456'],
  ])('takes the country code out of %s', (typed, chosen, countryIso, phoneNumber) => {
    expect(splitPhone(typed, chosen)).toEqual({ countryIso, phoneNumber })
  })

  it.each([
    ['98490 12345', 'IN'],
    ['9198490123', 'IN'], // ten digits that happen to start with 91
    ['', 'IN'],
    ['+999 12345678', 'IN'], // no country we know, so the form refuses it
  ])('leaves %s as typed', (typed, countryIso) => {
    expect(splitPhone(typed, countryIso)).toEqual({ countryIso, phoneNumber: typed })
  })
})
