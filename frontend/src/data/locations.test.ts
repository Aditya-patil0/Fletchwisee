import { afterEach, describe, expect, it, vi } from 'vitest'
import { formatCitySubtitle, formatCityValue, searchCitiesGlobal } from './locations'

describe('searchCitiesGlobal', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it('lists a city once when the built-in list and the search service both have it', async () => {
    const properties = { name: 'Hyderabad', state: 'Telangana', country: 'India', osm_value: 'city' }
    vi.stubGlobal(
      'fetch',
      vi.fn(async () =>
        Response.json({ features: [{ properties }, { properties: { ...properties, county: 'Hyderabad' } }] })
      )
    )

    const shown = (await searchCitiesGlobal('Hyderabad')).map(
      (city) => `${formatCityValue(city)} / ${formatCitySubtitle(city)}`
    )

    expect(shown).toContain('Hyderabad, Telangana / Telangana, India')
    expect(new Set(shown).size).toBe(shown.length)
  })
})
