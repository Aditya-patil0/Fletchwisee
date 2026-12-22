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

/**
 * The domain whose logo the job card shows: the company's website from the Catalog, else the address of the job
 * when it is on the company's own site. Null when neither is known; the card then shows the initials.
 */
export function logoDomainFor(website: string | null | undefined, jobUrl: string | null | undefined): string | null {
  const own = hostOf(website);
  if (own) return own;
  const host = hostOf(jobUrl);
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
