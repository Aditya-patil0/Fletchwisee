import { afterEach, describe, expect, it, vi } from 'vitest';
import { forgetCompanySearches, logoDomainFor, logoUrl, searchCompanyDomain } from './companyLogo';

afterEach(() => {
  vi.unstubAllEnvs();
  vi.unstubAllGlobals();
  forgetCompanySearches();
});

describe('logoDomainFor', () => {
  it('takes the website from the Catalog first', () => {
    expect(logoDomainFor('https://www.stripe.com/', 'https://boards.greenhouse.io/stripe/jobs/1')).toBe('stripe.com');
    expect(logoDomainFor('razorpay.com', null)).toBe('razorpay.com');
  });

  it('uses the job link only when it is on the company site', () => {
    expect(logoDomainFor(null, 'https://careers.acme.co.in/jobs/7')).toBe('acme.co.in');
    expect(logoDomainFor(null, 'https://jobs.example.com/apply')).toBe('example.com');
    expect(logoDomainFor(null, 'https://careers.ibm.com/job/1')).toBe('ibm.com');
    expect(logoDomainFor(null, 'https://boards.greenhouse.io/acme/jobs/1')).toBeNull();
    expect(logoDomainFor(null, 'https://acme.wd5.myworkdayjobs.com/en-US/careers/job/1')).toBeNull();
    expect(logoDomainFor(null, 'https://www.linkedin.com/jobs/view/1')).toBeNull();
  });

  it('knows the websites of well-known companies by name or Workday tenant', () => {
    expect(logoDomainFor(null, 'https://adzuna.in/land/1', 'NVIDIA Corporation')).toBe('nvidia.com');
    expect(logoDomainFor(null, null, 'Siemens Healthineers India Pvt. Ltd.')).toBe('siemens-healthineers.com');
    expect(logoDomainFor(null, null, 'Siemens Technology and Services Private Limited')).toBe('siemens.com');
    expect(logoDomainFor(null, 'https://boards.greenhouse.io/stripe/jobs/1', 'Stripe')).toBe('stripe.com');
    expect(logoDomainFor(null, 'https://nvidia.wd5.myworkdayjobs.com/NVIDIAExternalCareerSite/job/1', 'Nvidia Graphics'))
      .toBe('nvidia.com');
    expect(logoDomainFor(null, 'https://siemens.wd3.myworkdayjobs.com/en-US/careers/job/1', 'Unknown name')).toBe('siemens.com');
    expect(logoDomainFor('https://www.acme.com', null, 'Siemens')).toBe('acme.com');
  });

  it('does not take an ordinary word for a company', () => {
    expect(logoDomainFor(null, null, 'Apple')).toBe('apple.com');
    expect(logoDomainFor(null, null, 'Apple Tree Consulting')).toBeNull();
    expect(logoDomainFor(null, null, 'Target Solutions Pvt Ltd')).toBeNull();
    expect(logoDomainFor(null, null, 'Meta Infotech')).toBeNull();
  });

  it('gives null for nothing or a broken address', () => {
    expect(logoDomainFor(null, null)).toBeNull();
    expect(logoDomainFor('', 'not a url')).toBeNull();
  });

  it('asks the icon service for a large picture', () => {
    expect(logoUrl('acme.com')).toBe('https://www.google.com/s2/favicons?domain=acme.com&sz=128');
  });

  it('asks Brandfetch instead once its client id is set, with a 404 when it has no logo', () => {
    vi.stubEnv('VITE_BRANDFETCH_CLIENT_ID', 'id123');
    expect(logoUrl('siemens.com')).toBe(
      'https://cdn.brandfetch.io/domain/siemens.com/w/128/h/128/fallback/404/icon.png?c=id123'
    );
  });
});

describe('searchCompanyDomain', () => {
  const answer = (hits: unknown) => vi.fn(async () => new Response(JSON.stringify(hits), { status: 200 }));

  it('asks nothing without a client id', async () => {
    const fetchMock = answer([]);
    vi.stubGlobal('fetch', fetchMock);
    expect(await searchCompanyDomain('Acme')).toBeNull();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('finds the website by the name without "Pvt Ltd", once per company and page', async () => {
    vi.stubEnv('VITE_BRANDFETCH_CLIENT_ID', 'id123');
    const fetchMock = answer([
      { name: 'Healthineers Fans', domain: 'fans.example' },
      { name: 'Siemens Healthineers', domain: 'siemens-healthineers.com' },
    ]);
    vi.stubGlobal('fetch', fetchMock);
    expect(await searchCompanyDomain('Siemens Healthineers India Pvt. Ltd.')).toBe('siemens-healthineers.com');
    expect(await searchCompanyDomain('Siemens Healthineers')).toBe('siemens-healthineers.com');
    expect(fetchMock).toHaveBeenCalledTimes(1);
    expect(fetchMock).toHaveBeenCalledWith('https://api.brandfetch.io/v2/search/siemens%20healthineers?c=id123');
  });

  it('takes no logo of another company, and none when the search fails', async () => {
    vi.stubEnv('VITE_BRANDFETCH_CLIENT_ID', 'id123');
    vi.stubGlobal('fetch', answer([{ name: 'Acme Robotics', domain: 'acmerobotics.com' }]));
    expect(await searchCompanyDomain('Acme Foods')).toBeNull();
    vi.stubGlobal('fetch', vi.fn(async () => new Response('', { status: 429 })));
    expect(await searchCompanyDomain('Zylo Labs')).toBeNull();
  });
});
