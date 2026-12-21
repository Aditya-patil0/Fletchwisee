import { afterEach, describe, expect, it, vi } from 'vitest';
import { apiDashboard, apiJob } from '../test/apiDashboard';
import { markJob, readDashboard, saveDetails } from './dashboard';

const PROFILE = {
  fullName: 'Asha Rao',
  phone: '+919000000000',
  phoneCountry: 'IN',
  phoneOnWhatsApp: true,
  city: 'Pune',
  linkedinUrl: null,
  photo: null,
};

describe('dashboard API', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('turns the answers into what the forms use', async () => {
    const { saved } = await readDashboard(
      Response.json(
        apiDashboard({
          profile: PROFILE,
          preferences: {
            primaryRole: 'Data Engineer',
            secondaryRole: null,
            workModes: ['remote', 'onsite'],
            locations: ['Pune'],
          },
        })
      )
    );
    expect(saved.profile).toMatchObject({
      email: 'user@example.com',
      countryIso: 'IN',
      phoneNumber: '9000000000',
      linkedinUrl: '',
    });
    expect(saved.preferences).toEqual({
      primaryRole: 'Data Engineer',
      secondaryRole: '',
      workModes: ['Remote', 'Onsite'],
      preferredLocations: ['Pune'],
    });
    // Not filled in yet, so onboarding continues here.
    expect(saved.skillsCompanies).toBeUndefined();
    expect(saved.alerts).toBeUndefined();
  });

  it('asks for the phone number again when the API could not read it', async () => {
    const { saved } = await readDashboard(
      Response.json(apiDashboard({ profile: { ...PROFILE, phone: null } }))
    );
    expect(saved.profile?.phoneNumber).toBe('');
  });

  it('turns jobs into cards', async () => {
    const { jobs } = await readDashboard(
      Response.json(
        apiDashboard({
          jobs: [
            apiJob({ postedAt: new Date(Date.now() - 3 * 3600_000).toISOString() }),
            apiJob({
              id: 2,
              company: 'Stripe',
              location: null,
              workMode: 'unknown',
              companyType: 'gcc',
            }),
            apiJob({ id: 3, url: 'javascript:alert(1)' }),
            apiJob({ id: 4, companyType: 'other', source: 'adzuna' }),
          ],
        })
      )
    );
    expect(jobs[0]).toMatchObject({
      id: '1',
      monogram: 'AC',
      city: 'Pune',
      workMode: 'Remote',
      postedAgo: '3h ago',
      category: 'Product-based',
      applyUrl: 'https://example.com/jobs/1',
    });
    expect(jobs[1]).toMatchObject({ monogram: 'ST', city: 'Location not given', category: 'GCC' });
    expect(jobs[1].workMode).toBeUndefined();
    expect(jobs[2].applyUrl).toBeUndefined();
    expect(jobs[2].fromAdzuna).toBe(false);
    expect(jobs[3]).toMatchObject({ category: 'Other', fromAdzuna: true });
  });

  it('sends only the changed part, in the form the API stores', async () => {
    const fetchMock = vi.fn(async (url: string, init: RequestInit) => {
      void [url, init];
      return Response.json(apiDashboard());
    });
    vi.stubGlobal('fetch', fetchMock);
    await saveDetails({
      profile: {
        fullName: 'Asha Rao',
        email: 'user@example.com',
        countryIso: 'US',
        phoneNumber: '(415) 555-0192',
        city: 'Pune',
        isWhatsApp: false,
        linkedinUrl: '',
        photoDataUrl: null,
      },
    });
    expect(fetchMock.mock.calls[0][0]).toBe('/api/me/details');
    expect(JSON.parse(fetchMock.mock.calls[0][1].body as string)).toEqual({
      profile: {
        fullName: 'Asha Rao',
        phone: '+14155550192',
        phoneCountry: 'US',
        phoneOnWhatsApp: false,
        city: 'Pune',
        linkedinUrl: '',
        photo: null,
      },
    });
  });

  it('explains a session that has ended', async () => {
    vi.stubGlobal('fetch', async () => new Response(null, { status: 401 }));
    await expect(markJob('1', { saved: true, applied: false })).rejects.toThrow(
      'Your session has ended. Reload the page to sign in again.'
    );
  });
});
