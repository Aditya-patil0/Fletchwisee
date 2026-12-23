import { companyKey, knownCompanyDomain } from './knownCompanies';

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

/** Brandfetch's public client id (`VITE_BRANDFETCH_CLIENT_ID`), or null while it is not set. */
export function brandfetchClientId(): string | null {
  const id = (import.meta.env.VITE_BRANDFETCH_CLIENT_ID ?? '').trim();
  return id && !id.startsWith('dummy') ? id : null;
}

/**
 * The logo picture, loaded by the browser; nothing is stored by Fletchwisee. With a Brandfetch client id it is
 * Brandfetch's icon of the brand (404 when it has none, so the initials show); without one, Google's site icon.
 */
export function logoUrl(domain: string): string {
  const id = brandfetchClientId();
  if (id) {
    return `https://cdn.brandfetch.io/domain/${encodeURIComponent(domain)}/w/128/h/128/fallback/404/icon.png?c=${encodeURIComponent(id)}`;
  }
  return `https://www.google.com/s2/favicons?domain=${encodeURIComponent(domain)}&sz=128`;
}

interface SearchHit {
  name: string | null;
  domain: string;
}

/** True when the brand Brandfetch found is this company: the same name, or one name is the start of the other. */
function sameCompany(company: string, brand: string | null): boolean {
  if (!brand) return false;
  const a = companyKey(company);
  const b = companyKey(brand);
  if (!a || !b) return false;
  return a === b || a.startsWith(`${b} `) || b.startsWith(`${a} `);
}

/** Answers of this page only, so a company that shows on many cards is asked about once. Never kept after a reload. */
const searches = new Map<string, Promise<string | null>>();

/** At most this many searches run at once; Brandfetch allows 200 every 5 minutes from one address. */
const MAX_AT_ONCE = 3;
let running = 0;
const waiting: (() => void)[] = [];

async function inTurn<T>(work: () => Promise<T>): Promise<T> {
  if (running >= MAX_AT_ONCE) await new Promise<void>((resume) => waiting.push(resume));
  running++;
  try {
    return await work();
  } finally {
    running--;
    waiting.shift()?.();
  }
}

/**
 * The website of a company Brandfetch knows by this name, through its Brand Search API, called from the user's
 * browser. Null without a client id, when nothing matches, or when the best match is another company.
 */
export function searchCompanyDomain(company: string): Promise<string | null> {
  const id = brandfetchClientId();
  const key = companyKey(company);
  if (!id || !key) return Promise.resolve(null);
  const known = searches.get(key);
  if (known) return known;
  const search = inTurn(async () => {
    try {
      const response = await fetch(
        `https://api.brandfetch.io/v2/search/${encodeURIComponent(key)}?c=${encodeURIComponent(id)}`
      );
      if (!response.ok) return null;
      const hits = (await response.json()) as SearchHit[];
      const hit = Array.isArray(hits) ? hits.find((h) => h && typeof h.domain === 'string' && sameCompany(company, h.name)) : null;
      return hit ? hit.domain : null;
    } catch {
      return null;
    }
  });
  searches.set(key, search);
  return search;
}

/** For tests: forget the answers of this page. */
export function forgetCompanySearches(): void {
  searches.clear();
}
