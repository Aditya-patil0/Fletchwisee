import { describe, expect, it } from 'vitest';
import { logoDomainFor, logoUrl } from './companyLogo';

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

  it('gives null for nothing or a broken address', () => {
    expect(logoDomainFor(null, null)).toBeNull();
    expect(logoDomainFor('', 'not a url')).toBeNull();
  });

  it('asks the icon service for a large picture', () => {
    expect(logoUrl('acme.com')).toBe('https://www.google.com/s2/favicons?domain=acme.com&sz=128');
  });
});
