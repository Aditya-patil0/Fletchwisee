// SAMPLE data for the admin dashboard. Every person and company here is made up.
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

/** From this many failed fetches in a row, a company is flagged for review. */
export const FAILING_THRESHOLD = 5;

/** Inactive companies are not fetched, so they need no attention. */
export function isFailing(company: AdminCompany): boolean {
  return company.active && company.consecutiveFailures >= FAILING_THRESHOLD;
}

export const SAMPLE_COMPANIES: AdminCompany[] = [
  { id: 1, name: 'Acme Labs', type: 'Product', slug: 'acmelabs', website: 'https://acmelabs.example.com', active: true, openJobs: 42, lastFetch: '2 h ago', consecutiveFailures: 0 },
  { id: 2, name: 'CloudScale Systems', type: 'Product', slug: 'cloudscale', website: 'https://cloudscale.example.com', active: true, openJobs: 68, lastFetch: '2 h ago', consecutiveFailures: 0 },
  { id: 3, name: 'TechVantage', type: 'Product', slug: 'techvantage', website: 'https://techvantage.example.com', active: true, openJobs: 19, lastFetch: '2 h ago', consecutiveFailures: 1 },
  { id: 4, name: 'Nexus Platform', type: 'Startup', slug: 'nexusplatform', website: 'https://nexusplatform.example.com', active: true, openJobs: 0, lastFetch: '2 h ago', consecutiveFailures: 6 },
  { id: 5, name: 'ZetaLabs', type: 'Service', slug: 'zetalabs', website: 'https://zetalabs.example.com', active: false, openJobs: 27, lastFetch: '12 d ago', consecutiveFailures: 0 },
  { id: 6, name: 'PayNimbus', type: 'Product', slug: 'paynimbus', website: 'https://paynimbus.example.com', active: true, openJobs: 34, lastFetch: '2 h ago', consecutiveFailures: 5 },
  { id: 7, name: 'Orbit Software', type: 'Product', slug: 'orbitsoftware', website: 'https://orbitsoftware.example.com', active: true, openJobs: 51, lastFetch: '2 h ago', consecutiveFailures: 0 },
  { id: 8, name: 'QuickBasket', type: 'Startup', slug: 'quickbasket', website: 'https://quickbasket.example.com', active: true, openJobs: 14, lastFetch: '2 h ago', consecutiveFailures: 0 },
  { id: 9, name: 'InnoTech Services', type: 'Service', slug: 'innotech', website: 'https://innotech.example.com', active: true, openJobs: 39, lastFetch: '2 h ago', consecutiveFailures: 0 },
  { id: 10, name: 'Brightpath Digital', type: 'Service', slug: 'brightpath', website: '', active: true, openJobs: 88, lastFetch: '2 h ago', consecutiveFailures: 0 },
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
  { id: 1, name: 'Backend Engineer', titleKeywords: ['backend', 'back end', 'back-end', 'server side', '.net developer', 'java developer'], matchedToday: 41 },
  { id: 2, name: 'Frontend Engineer', titleKeywords: ['frontend', 'front end', 'front-end', 'react developer', 'ui engineer'], matchedToday: 27 },
  { id: 3, name: 'Full Stack Engineer', titleKeywords: ['full stack', 'fullstack', 'full-stack'], matchedToday: 33 },
  { id: 4, name: 'Mobile Engineer', titleKeywords: ['android', 'ios', 'mobile engineer', 'mobile developer'], matchedToday: 12 },
  { id: 5, name: 'Data Engineer', titleKeywords: ['data engineer', 'etl developer', 'data platform'], matchedToday: 18 },
  { id: 6, name: 'Data Scientist', titleKeywords: ['data scientist', 'machine learning', 'ml engineer'], matchedToday: 15 },
  { id: 7, name: 'DevOps Engineer', titleKeywords: ['devops', 'sre', 'site reliability', 'platform engineer', 'cloud engineer'], matchedToday: 16 },
  { id: 8, name: 'QA Engineer', titleKeywords: ['qa engineer', 'test engineer', 'sdet', 'quality engineer', 'automation engineer'], matchedToday: 9 },
];

export type Slot = 'Morning' | 'Afternoon' | 'Evening';

/** A finished row of `fetch_runs`. */
export interface AdminFetchRun {
  id: number;
  day: string;
  slot: Slot;
  /** Start time, from Fetch:SlotTimes in the API settings. */
  time: string;
  status: 'Success' | 'Partial' | 'Failed';
  companiesTotal: number;
  failedCompanies: string[];
  jobsNew: number;
}

/** Newest first. */
export const SAMPLE_FETCH_RUNS: AdminFetchRun[] = [
  { id: 3, day: 'Today', slot: 'Morning', time: '6:00 AM', status: 'Partial', companiesTotal: 9, failedCompanies: ['Nexus Platform', 'PayNimbus', 'TechVantage'], jobsNew: 64 },
  { id: 2, day: 'Yesterday', slot: 'Evening', time: '5:00 PM', status: 'Partial', companiesTotal: 9, failedCompanies: ['Nexus Platform', 'PayNimbus'], jobsNew: 38 },
  { id: 1, day: 'Yesterday', slot: 'Afternoon', time: '12:00 PM', status: 'Partial', companiesTotal: 9, failedCompanies: ['Nexus Platform', 'PayNimbus'], jobsNew: 47 },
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
  { code: 'free', name: 'Free', priceInr: 0, maxAlertTimes: 1, maxJobsPerEmail: 4, allowsOnDemand: false },
  { code: 'pro', name: 'Pro', priceInr: 200, maxAlertTimes: 3, maxJobsPerEmail: null, allowsOnDemand: false },
  { code: 'premium', name: 'Premium', priceInr: 1000, maxAlertTimes: 3, maxJobsPerEmail: null, allowsOnDemand: true },
];

/** A finished row of `email_deliveries`. */
export interface AdminEmail {
  id: number;
  daysAgo: number;
  slot: Slot;
  jobCount: number;
  status: 'Sent' | 'Failed';
}

/** A row of `users` with its preferences. The phone number is left out: it is stored encrypted. */
export interface AdminUser {
  id: number;
  name: string;
  email: string;
  plan: AdminPlan;
  roles: string[];
  workModes: string[];
  locations: string[];
  skills: string[];
  companyTypes: CompanyType[];
  /** The times the user asked for. The plan limits how many are used. */
  alertTimes: string[];
  joinedDaysAgo: number;
  lastLogin: string;
  isActive: boolean;
  isAdmin: boolean;
  onboardingCompleted: boolean;
  unsubscribed: boolean;
  /** Newest first. */
  emails: AdminEmail[];
}

export type UserStatus = 'Active' | 'Onboarding' | 'Unsubscribed' | 'Disabled';

/** The one status that matters most; only Active users get emails. */
export function getUserStatus(user: AdminUser): UserStatus {
  if (!user.isActive) return 'Disabled';
  if (user.unsubscribed) return 'Unsubscribed';
  return user.onboardingCompleted ? 'Active' : 'Onboarding';
}

export function hasFailedEmail(user: AdminUser): boolean {
  return user.emails.some((email) => email.status === 'Failed');
}

export const SAMPLE_USERS: AdminUser[] = [
  {
    id: 1, name: 'Priya Sharma', email: 'priya.sharma@example.com', plan: 'pro',
    roles: ['Full Stack Engineer', 'Backend Engineer'], workModes: ['Hybrid'], locations: ['Bengaluru', 'Hyderabad'],
    skills: ['React', 'Node.js', 'TypeScript', 'PostgreSQL', 'AWS'], companyTypes: ['Product'],
    alertTimes: ['7:30 AM', '1:30 PM', '6:30 PM'], joinedDaysAgo: 48, lastLogin: '2 h ago',
    isActive: true, isAdmin: false, onboardingCompleted: true, unsubscribed: false,
    emails: [
      { id: 1, daysAgo: 0, slot: 'Morning', jobCount: 12, status: 'Sent' },
      { id: 2, daysAgo: 1, slot: 'Evening', jobCount: 8, status: 'Sent' },
      { id: 3, daysAgo: 1, slot: 'Afternoon', jobCount: 15, status: 'Failed' },
    ],
  },
  {
    id: 2, name: 'Rohan Verma', email: 'rohan.verma@example.com', plan: 'premium',
    roles: ['Backend Engineer'], workModes: ['Remote'], locations: [],
    skills: ['Go', 'Kubernetes', 'PostgreSQL', 'Kafka', 'gRPC'], companyTypes: ['Product', 'Startup'],
    alertTimes: ['8:00 AM', '1:30 PM', '6:30 PM'], joinedDaysAgo: 36, lastLogin: '15 min ago',
    isActive: true, isAdmin: true, onboardingCompleted: true, unsubscribed: false,
    emails: [
      { id: 4, daysAgo: 0, slot: 'Morning', jobCount: 5, status: 'Sent' },
      { id: 5, daysAgo: 1, slot: 'Evening', jobCount: 14, status: 'Sent' },
    ],
  },
  {
    id: 3, name: 'Ananya Nair', email: 'ananya.nair@example.com', plan: 'free',
    roles: ['Frontend Engineer'], workModes: ['Hybrid'], locations: ['Bengaluru'],
    skills: ['React', 'TypeScript', 'Tailwind CSS', 'Next.js'], companyTypes: ['Product', 'Startup'],
    alertTimes: ['7:30 AM'], joinedDaysAgo: 21, lastLogin: '1 d ago',
    isActive: true, isAdmin: false, onboardingCompleted: true, unsubscribed: false,
    emails: [
      { id: 6, daysAgo: 0, slot: 'Morning', jobCount: 4, status: 'Sent' },
      { id: 7, daysAgo: 1, slot: 'Morning', jobCount: 4, status: 'Sent' },
    ],
  },
  {
    id: 4, name: 'Vikram Reddy', email: 'vikram.reddy@example.com', plan: 'pro',
    roles: ['DevOps Engineer'], workModes: ['Hybrid', 'Onsite'], locations: ['Hyderabad', 'Chennai'],
    skills: ['AWS', 'Docker', 'Terraform', 'Kubernetes', 'Linux'], companyTypes: ['Product'],
    alertTimes: ['7:30 AM', '6:30 PM'], joinedDaysAgo: 60, lastLogin: '9 d ago',
    isActive: true, isAdmin: false, onboardingCompleted: true, unsubscribed: true,
    emails: [
      { id: 8, daysAgo: 10, slot: 'Evening', jobCount: 9, status: 'Sent' },
      { id: 9, daysAgo: 11, slot: 'Morning', jobCount: 7, status: 'Sent' },
    ],
  },
  {
    id: 5, name: 'Sneha Patel', email: 'sneha.patel@example.com', plan: 'free',
    roles: ['Data Scientist', 'Data Engineer'], workModes: ['Onsite'], locations: ['Mumbai', 'Pune'],
    skills: ['SQL', 'Python', 'Power BI'], companyTypes: ['Service'],
    alertTimes: ['7:30 AM'], joinedDaysAgo: 25, lastLogin: '6 d ago',
    isActive: false, isAdmin: false, onboardingCompleted: true, unsubscribed: false,
    emails: [{ id: 10, daysAgo: 6, slot: 'Morning', jobCount: 4, status: 'Sent' }],
  },
  {
    id: 6, name: 'Karthik Deshmukh', email: 'karthik.deshmukh@example.com', plan: 'free',
    roles: [], workModes: [], locations: [], skills: [], companyTypes: [], alertTimes: [],
    joinedDaysAgo: 0, lastLogin: '4 h ago',
    isActive: true, isAdmin: false, onboardingCompleted: false, unsubscribed: false, emails: [],
  },
  {
    id: 7, name: 'Meera Iyer', email: 'meera.iyer@example.com', plan: 'pro',
    roles: ['Full Stack Engineer', 'Frontend Engineer'], workModes: ['Remote'], locations: [],
    skills: ['React', 'Node.js', 'TypeScript', 'MongoDB'], companyTypes: ['Startup', 'Product'],
    alertTimes: ['7:30 AM', '1:30 PM', '6:30 PM'], joinedDaysAgo: 4, lastLogin: '50 min ago',
    isActive: true, isAdmin: false, onboardingCompleted: true, unsubscribed: false,
    emails: [
      { id: 11, daysAgo: 0, slot: 'Morning', jobCount: 10, status: 'Failed' },
      { id: 12, daysAgo: 1, slot: 'Evening', jobCount: 13, status: 'Sent' },
    ],
  },
];

/** One admin change, as `audit_log` will record it. */
export interface AdminActivity {
  id: number;
  category: 'Catalog' | 'Users';
  message: string;
  time: string;
}

/** Newest first. */
export const SAMPLE_ACTIVITY: AdminActivity[] = [
  { id: 4, category: 'Catalog', message: 'Added company Acme Labs', time: '1 d ago' },
  { id: 3, category: 'Catalog', message: 'Updated role Backend Engineer', time: '2 d ago' },
  { id: 2, category: 'Users', message: 'Disabled user Sneha Patel', time: '6 d ago' },
  { id: 1, category: 'Catalog', message: 'Set ZetaLabs to inactive', time: '12 d ago' },
];
