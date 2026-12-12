// SAMPLE data for the admin Insights tab, the one admin tab without an API. Every company here is made up.
// Field names and values follow docs/schema.md, so the API can replace this file later.

export type CompanyType = 'Product' | 'Service' | 'Startup';

/** The `company_types` table. */
export const COMPANY_TYPES: CompanyType[] = ['Product', 'Service', 'Startup'];

/** A row of `companies`, plus its number of open jobs. The ATS is always Greenhouse. */
export interface AdminCompany {
  id: number;
  name: string;
  type: CompanyType;
  /** Greenhouse board token. */
  slug: string;
  website: string;
  active: boolean;
  openJobs: number;
  /** Null until the first fetch. */
  lastFetch: string | null;
  consecutiveFailures: number;
}

export const SAMPLE_COMPANIES: AdminCompany[] = [
  {
    id: 1,
    name: 'Acme Labs',
    type: 'Product',
    slug: 'acmelabs',
    website: 'https://acmelabs.example.com',
    active: true,
    openJobs: 42,
    lastFetch: '2 h ago',
    consecutiveFailures: 0,
  },
  {
    id: 2,
    name: 'CloudScale Systems',
    type: 'Product',
    slug: 'cloudscale',
    website: 'https://cloudscale.example.com',
    active: true,
    openJobs: 68,
    lastFetch: '2 h ago',
    consecutiveFailures: 0,
  },
  {
    id: 3,
    name: 'TechVantage',
    type: 'Product',
    slug: 'techvantage',
    website: 'https://techvantage.example.com',
    active: true,
    openJobs: 19,
    lastFetch: '2 h ago',
    consecutiveFailures: 1,
  },
  {
    id: 4,
    name: 'Nexus Platform',
    type: 'Startup',
    slug: 'nexusplatform',
    website: 'https://nexusplatform.example.com',
    active: true,
    openJobs: 0,
    lastFetch: '2 h ago',
    consecutiveFailures: 6,
  },
  {
    id: 5,
    name: 'ZetaLabs',
    type: 'Service',
    slug: 'zetalabs',
    website: 'https://zetalabs.example.com',
    active: false,
    openJobs: 27,
    lastFetch: '12 d ago',
    consecutiveFailures: 0,
  },
  {
    id: 6,
    name: 'PayNimbus',
    type: 'Product',
    slug: 'paynimbus',
    website: 'https://paynimbus.example.com',
    active: true,
    openJobs: 34,
    lastFetch: '2 h ago',
    consecutiveFailures: 5,
  },
  {
    id: 7,
    name: 'Orbit Software',
    type: 'Product',
    slug: 'orbitsoftware',
    website: 'https://orbitsoftware.example.com',
    active: true,
    openJobs: 51,
    lastFetch: '2 h ago',
    consecutiveFailures: 0,
  },
  {
    id: 8,
    name: 'QuickBasket',
    type: 'Startup',
    slug: 'quickbasket',
    website: 'https://quickbasket.example.com',
    active: true,
    openJobs: 14,
    lastFetch: '2 h ago',
    consecutiveFailures: 0,
  },
  {
    id: 9,
    name: 'InnoTech Services',
    type: 'Service',
    slug: 'innotech',
    website: 'https://innotech.example.com',
    active: true,
    openJobs: 39,
    lastFetch: '2 h ago',
    consecutiveFailures: 0,
  },
  {
    id: 10,
    name: 'Brightpath Digital',
    type: 'Service',
    slug: 'brightpath',
    website: '',
    active: true,
    openJobs: 88,
    lastFetch: '2 h ago',
    consecutiveFailures: 0,
  },
];

/** A row of `roles`, plus how many jobs it matched today. */
export interface AdminRole {
  id: number;
  name: string;
  /** Phrases looked for in job titles. */
  titleKeywords: string[];
  matchedToday: number;
}

// The names and keywords are the ones the database is seeded with.
export const SAMPLE_ROLES: AdminRole[] = [
  {
    id: 1,
    name: 'Backend Engineer',
    titleKeywords: [
      'backend',
      'back end',
      'back-end',
      'server side',
      '.net developer',
      'java developer',
    ],
    matchedToday: 41,
  },
  {
    id: 2,
    name: 'Frontend Engineer',
    titleKeywords: ['frontend', 'front end', 'front-end', 'react developer', 'ui engineer'],
    matchedToday: 27,
  },
  {
    id: 3,
    name: 'Full Stack Engineer',
    titleKeywords: ['full stack', 'fullstack', 'full-stack'],
    matchedToday: 33,
  },
  {
    id: 4,
    name: 'Mobile Engineer',
    titleKeywords: ['android', 'ios', 'mobile engineer', 'mobile developer'],
    matchedToday: 12,
  },
  {
    id: 5,
    name: 'Data Engineer',
    titleKeywords: ['data engineer', 'etl developer', 'data platform'],
    matchedToday: 18,
  },
  {
    id: 6,
    name: 'Data Scientist',
    titleKeywords: ['data scientist', 'machine learning', 'ml engineer'],
    matchedToday: 15,
  },
  {
    id: 7,
    name: 'DevOps Engineer',
    titleKeywords: ['devops', 'sre', 'site reliability', 'platform engineer', 'cloud engineer'],
    matchedToday: 16,
  },
  {
    id: 8,
    name: 'QA Engineer',
    titleKeywords: [
      'qa engineer',
      'test engineer',
      'sdet',
      'quality engineer',
      'automation engineer',
    ],
    matchedToday: 9,
  },
];

export type AdminPlan = 'free' | 'pro' | 'premium';

/** The `plans` table, as the database is seeded. */
export const PLANS: {
  code: AdminPlan;
  name: string;
  priceInr: number;
  /** `max_slots_per_day`. */
  maxAlertTimes: number;
  /** Null means all jobs. */
  maxJobsPerEmail: number | null;
  allowsOnDemand: boolean;
}[] = [
  {
    code: 'free',
    name: 'Free',
    priceInr: 0,
    maxAlertTimes: 1,
    maxJobsPerEmail: 4,
    allowsOnDemand: false,
  },
  {
    code: 'pro',
    name: 'Pro',
    priceInr: 200,
    maxAlertTimes: 3,
    maxJobsPerEmail: null,
    allowsOnDemand: false,
  },
  {
    code: 'premium',
    name: 'Premium',
    priceInr: 1000,
    maxAlertTimes: 3,
    maxJobsPerEmail: null,
    allowsOnDemand: true,
  },
];
