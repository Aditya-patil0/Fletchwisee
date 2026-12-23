import { render, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { forgetCompanySearches } from '../lib/companyLogo';
import { CompanyLogo } from './CompanyLogo';

/** Every observed element is on the screen at once. */
class OnScreen {
  private readonly callback: IntersectionObserverCallback;
  constructor(callback: IntersectionObserverCallback) {
    this.callback = callback;
  }
  observe(element: Element) {
    this.callback([{ isIntersecting: true, target: element } as IntersectionObserverEntry], this as never);
  }
  disconnect() {}
}

afterEach(() => {
  vi.unstubAllEnvs();
  vi.unstubAllGlobals();
  forgetCompanySearches();
});

describe('CompanyLogo', () => {
  it('shows the initials while nothing is known about the company', () => {
    const { container } = render(<CompanyLogo company="Zylo Labs" monogram="ZL" theme="dark" />);
    expect(container).toHaveTextContent('ZL');
    expect(container.querySelector('img')).toBeNull();
  });

  it('finds the logo of a company by its name through Brandfetch, once it is on the screen', async () => {
    vi.stubEnv('VITE_BRANDFETCH_CLIENT_ID', 'id123');
    vi.stubGlobal('IntersectionObserver', OnScreen);
    const fetchMock = vi.fn(
      async () => new Response(JSON.stringify([{ name: 'Zylo Labs', domain: 'zylo.dev' }]), { status: 200 })
    );
    vi.stubGlobal('fetch', fetchMock);

    const { container } = render(<CompanyLogo company="Zylo Labs Pvt Ltd" monogram="ZL" theme="dark" />);
    await waitFor(() =>
      expect(container.querySelector('img')).toHaveAttribute(
        'src',
        'https://cdn.brandfetch.io/domain/zylo.dev/w/128/h/128/fallback/404/icon.png?c=id123'
      )
    );
    expect(container.querySelector('img')).toHaveAttribute('referrerpolicy', 'strict-origin-when-cross-origin');
  });

  it('does not search when the website is already known', () => {
    vi.stubEnv('VITE_BRANDFETCH_CLIENT_ID', 'id123');
    vi.stubGlobal('IntersectionObserver', OnScreen);
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
    const { container } = render(<CompanyLogo domain="siemens.com" company="Siemens" monogram="SI" theme="light" />);
    expect(container.querySelector('img')?.getAttribute('src')).toContain('cdn.brandfetch.io/domain/siemens.com/');
    expect(fetchMock).not.toHaveBeenCalled();
  });
});
