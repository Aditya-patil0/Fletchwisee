import '@testing-library/jest-dom/vitest'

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
