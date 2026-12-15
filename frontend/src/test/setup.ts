import '@testing-library/jest-dom/vitest'
import { afterEach, vi } from 'vitest'
import { resetPlans } from '../data/plans'
import { resetProfileLimits } from '../data/limits'

// jsdom has no matchMedia. Report "prefers reduced motion" so animations stay out of the tests.
window.matchMedia = (query) =>
  ({
    matches: query.includes('prefers-reduced-motion'),
    media: query,
    onchange: null,
    addListener: () => {},
    removeListener: () => {},
    addEventListener: () => {},
    removeEventListener: () => {},
    dispatchEvent: () => false,
  }) as MediaQueryList

// The address decides which page is open, so every test starts at the root, with the default settings.
afterEach(() => {
  window.history.replaceState(null, '', '/')
  vi.unstubAllEnvs()
  resetPlans()
  resetProfileLimits()
})
