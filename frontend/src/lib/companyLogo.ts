import { knownCompanyDomain } from './knownCompanies';

/** Hosts of job boards and job sites: a link there says nothing about the company's own website. */
const NOT_COMPANY_SITES = [
  'greenhouse.io',
  'lever.co',
  'ashbyhq.com',
  'smartrecruiters.com',
  'myworkdayjobs.com',
  'workday.com',
  'adzuna.in',
  'adzuna.com',
  'google.com',
  'linkedin.com',
  'indeed.com',
  'naukri.com',
  'glassdoor.com',
  'glassdoor.co.in',
  'instahyre.com',
  'foundit.in',
  'wellfound.com',
  'workable.com',
  'recruitee.com',
  'bamboohr.com',
  'icims.com',
  'successfactors.com',
  'taleo.net',
  'oraclecloud.com',
  'zohorecruit.com',
  'freshteam.com',
  'keka.com',
  'darwinbox.in',
  'shine.com',
  'timesjobs.com',
  'apna.co',
  'hirist.tech',
  'iimjobs.com',
  'cutshort.io',
  'jooble.org',
  'talent.com',
  'simplyhired.com',
  'ziprecruiter.com',
  'monster.com',
  'jobvite.com',
  'myworkdaysite.com',
  'eightfold.ai',
  'phenompeople.com',
  'teamtailor.com',
  'breezy.hr',
  'jobs.personio.de',
  'careerjet.co.in',
  'bebee.com',
];

/** The middle part of addresses like example.co.in or example.com.au. */
const SECOND_LEVEL = ['co', 'com', 'org', 'net', 'ac', 'gov', 'edu'];

function hostOf(url: string | null | undefined): string | null {
  if (!url) return null;
  try {
    const host = new URL(/^https?:\/\//i.test(url) ? url : `https://${url}`).hostname.toLowerCase();
    return host.includes('.') ? host.replace(/^www\./, '') : null;
  } catch {
    return null;
  }
}

/** nvidia.wd5.myworkdayjobs.com is the Workday board of the tenant "nvidia". */
function workdayTenant(host: string): string | null {
  const match = /^([a-z0-9-]+)\.wd\d+\.myworkday(?:jobs|site)\.com$/.exec(host);
  return match ? match[1] : null;
}

/**
 * The domain whose logo the job card shows: the company's website from the Catalog, else the website of a
 * well-known company by its name (or its Workday tenant), else the address of the job when it is on the company's
 * own site. Null when none is known; the card then shows the initials.
 */
export function logoDomainFor(
  website: string | null | undefined,
  jobUrl: string | null | undefined,
  company?: string | null
): string | null {
  const own = hostOf(website);
  if (own) return own;
  const known = knownCompanyDomain(company);
  if (known) return known;
  const host = hostOf(jobUrl);
  const tenant = host ? workdayTenant(host) : null;
  if (tenant) return knownCompanyDomain(tenant);
  if (!host || NOT_COMPANY_SITES.some((site) => host === site || host.endsWith(`.${site}`))) return null;
  const parts = host.split('.');
  // careers.example.com and jobs.example.co.in show the logo of example.com and example.co.in.
  const isCountrySuffix =
    parts.length > 2 && parts[parts.length - 1].length === 2 && SECOND_LEVEL.includes(parts[parts.length - 2]);
  return parts.slice(isCountrySuffix ? -3 : -2).join('.');
}

/** The logo picture. The browser loads it from Google's icon service; nothing is stored by Fletchwisee. */
export function logoUrl(domain: string): string {
  return `https://www.google.com/s2/favicons?domain=${encodeURIComponent(domain)}&sz=128`;
}
