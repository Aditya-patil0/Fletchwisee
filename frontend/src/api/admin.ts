import { send } from './client';
import type { ProfileLimits } from '../data/limits';

/*
 * The admin API. Every call needs a session with the admin role; the API checks it again each time.
 * The shapes follow the C# records in `JobAlert.Api/Admin/`.
 */

export interface FetchRun {
  id: number;
  slot: 'morning' | 'afternoon' | 'evening';
  startedAt: string;
  finishedAt: string | null;
  status: 'running' | 'success' | 'partial' | 'failed';
  companiesTotal: number;
  companiesFailed: number;
  jobsSeen: number;
  jobsNew: number;
  errorSummary: string | null;
}

/** Something an admin should look at. `entityType` is for example "company" or "fetch_run". */
export interface AttentionItem {
  kind: string;
  severity: 'error' | 'warning' | 'info';
  message: string;
  entityType: string | null;
  entityId: string | null;
}

/** One row of `audit_log`. `actor` is the admin's name or email; null if the account was deleted. */
export interface ActivityEntry {
  id: number;
  at: string;
  actorUserId: string | null;
  actor: string | null;
  action: string;
  entityType: string;
  entityId: string;
  /** The name of what changed, at the time of the change. Null for very old entries. */
  entityName: string | null;
}

export interface Health {
  generatedAt: string;
  days: number;
  workersEnabled: boolean;
  emailConfigured: boolean;
  users: {
    total: number;
    active: number;
    onboarding: number;
    unsubscribed: number;
    disabled: number;
    admins: number;
  };
  /** By plan code: free, pro, premium. */
  usersByPlan: Record<string, number>;
  companies: { total: number; active: number; inactive: number; failing: number };
  lastRun: FetchRun | null;
  /** Newest first. */
  recentRuns: FetchRun[];
  /** Alert slots by status, for example `{ idle: 40, pending: 2 }`. */
  schedule: Record<string, number>;
  emails: {
    /** Emails of the chosen period by status. */
    byStatus: Record<string, number>;
    sentLast24h: number;
    dailyLimit: number;
    /** How long the oldest email has been waiting to be sent, or null if none waits. */
    oldestReadyMinutes: number | null;
  };
  attention: AttentionItem[];
  /** The newest admin changes. */
  recentActivity: ActivityEntry[];
  /** Alerts the health monitor emailed to the admins in the period, newest first, at most 10. */
  recentAlerts: { subject: string; at: string }[];
}

/** Counts and what needs attention. `days` (1 to 90) is the period of the email counts. */
export async function getHealth(days: number): Promise<Health> {
  return (await send(`/api/admin/health?days=${days}`, { method: 'GET' })).json();
}

export interface CompanyType {
  id: number;
  code: string;
  name: string;
}

export type BoardType = 'greenhouse' | 'lever' | 'ashby' | 'smartrecruiters' | 'workday';

export interface CompanyBoard {
  atsType: BoardType | 'api';
  slug: string;
  host: string | null;
  site: string | null;
}

export interface Company extends CompanyBoard {
  id: number;
  name: string;
  companyTypeId: number;
  /** The type's name, for example "Product-based". */
  companyType: string;
  /** Brought by a job search API, so it has no board. */
  isFromApi: boolean;
  website: string | null;
  isActive: boolean;
  openJobs: number;
  lastFetchedAt: string | null;
  lastFetchStatus: 'ok' | 'failed' | null;
  lastError: string | null;
  consecutiveFailures: number;
  /** Active and failed too many times in a row. */
  isFailing: boolean;
  createdAt: string;
}

/** What the form edits. The rest comes from the fetch worker. */
export interface CompanyDraft extends CompanyBoard {
  name: string;
  companyTypeId: number;
  website: string | null;
  isActive: boolean;
}

export interface CompanyQuery {
  search?: string;
  typeId?: number;
  active?: boolean;
  failing?: boolean;
  /** True: only companies the job search APIs brought. */
  fromApi?: boolean;
  page: number;
  pageSize: number;
}

export interface Page<T> {
  items: T[];
  total: number;
}

export async function getCompanyTypes(): Promise<CompanyType[]> {
  return (await send('/api/admin/company-types', { method: 'GET' })).json();
}

/** One page of companies, by name. */
export async function getCompanies(query: CompanyQuery): Promise<Page<Company>> {
  return (await send(`/api/admin/companies?${toParams(query)}`, { method: 'GET' })).json();
}

/** Adds a company when `id` is null, otherwise saves the changes. */
export async function saveCompany(id: number | null, draft: CompanyDraft): Promise<Company> {
  const url = id === null ? '/api/admin/companies' : `/api/admin/companies/${id}`;
  return (await send(url, { method: id === null ? 'POST' : 'PUT', body: draft })).json();
}

/** Sets the failure count back to 0, after the cause was fixed. */
export async function resetCompanyFailures(id: number): Promise<Company> {
  return (await send(`/api/admin/companies/${id}/reset-failures`)).json();
}

/** Deletes the company and all its stored jobs. */
export async function deleteCompany(id: number): Promise<void> {
  await send(`/api/admin/companies/${id}?confirm=true`, { method: 'DELETE' });
}

export interface SlugCheck {
  found: boolean;
  jobCount: number;
  error: string | null;
}

/** Asks the job board service whether the board exists, without saving anything. */
export async function checkSlug({ atsType, slug, host, site }: CompanyBoard): Promise<SlugCheck> {
  // These services can be slow, and the API tries again.
  return (
    await send('/api/admin/companies/check-slug', { body: { atsType, slug, host, site }, timeout: 60_000 })
  ).json();
}

export interface Role {
  id: number;
  name: string;
  slug: string;
  titleKeywords: string[];
  isActive: boolean;
  sortOrder: number;
  /** Users who follow the role. */
  followers: number;
  /** Jobs first seen in the last 24 hours that match it. */
  matchedLast24h: number;
  createdAt: string;
  updatedAt: string;
}

export interface RoleDraft {
  name: string;
  titleKeywords: string[];
  isActive: boolean;
}

/** What rebuilding the matches of recent jobs did. */
export interface Backfill {
  removed: number;
  added: number;
  since: string;
}

/** `backfill` is null when the change did not need the matches rebuilt. */
export interface RoleSaved {
  role: Role;
  backfill: Backfill | null;
}

export async function getRoles(): Promise<Role[]> {
  return (await send('/api/admin/roles', { method: 'GET' })).json();
}

/** Adds a role when `id` is null, otherwise saves the changes. New keywords are matched with recent jobs at once. */
export async function saveRole(id: number | null, draft: RoleDraft): Promise<RoleSaved> {
  const url = id === null ? '/api/admin/roles' : `/api/admin/roles/${id}`;
  return (await send(url, { method: id === null ? 'POST' : 'PUT', body: draft })).json();
}

/** Matches the recent jobs with the role's keywords again. */
export async function rebuildRoleMatches(id: number): Promise<RoleSaved> {
  return (await send(`/api/admin/roles/${id}/backfill`)).json();
}

/** Refused with a message while users follow the role. */
export async function deleteRole(id: number): Promise<void> {
  await send(`/api/admin/roles/${id}`, { method: 'DELETE' });
}

export type UserStatus = 'active' | 'onboarding' | 'unsubscribed' | 'disabled';
export type PlanCode = 'free' | 'pro' | 'premium';

/** A user in the admin list. `failedEmails` counts the last 7 days. */
export interface AdminUser {
  id: string;
  fullName: string | null;
  email: string;
  plan: PlanCode;
  isAdmin: boolean;
  /** The one that matters most; only active users get emails. */
  status: UserStatus;
  alertsEnabled: boolean;
  /** False only for an account made when password sign-up existed, until its owner signs in with Google. */
  usesGoogle: boolean;
  primaryRole: string | null;
  failedEmails: number;
  createdAt: string;
  lastLoginAt: string | null;
}

export interface AdminUserEmail {
  id: number;
  slot: string;
  localDate: string;
  status: 'ready' | 'sending' | 'sent' | 'failed' | 'bounced' | 'complained';
  jobCount: number;
  totalMatches: number;
  queuedAt: string;
  sentAt: string | null;
  error: string | null;
}

/** One user, for the side panel. The phone number is never sent. */
export interface AdminUserDetails {
  user: AdminUser;
  city: string | null;
  timezone: string;
  /** The primary role first. */
  roles: string[];
  companyTypes: string[];
  workModes: string[];
  locations: string[];
  skills: string[];
  experience: string | null;
  /** In the order of the day. "08:30:00" is the user's own time. */
  slots: { slot: string; localTime: string; isEnabled: boolean; status: string }[];
  /** The last 10, newest first. */
  recentEmails: AdminUserEmail[];
  savedJobs: number;
}

export interface UserQuery {
  search?: string;
  plan?: PlanCode;
  status?: UserStatus;
  failedEmail?: boolean;
  admin?: boolean;
  page: number;
  pageSize: number;
}

/** What an admin can change. Left out means unchanged. */
export interface UserChange {
  plan?: PlanCode;
  isAdmin?: boolean;
  isActive?: boolean;
}

function toParams(query: object): URLSearchParams {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (value !== undefined && value !== '') params.set(key, String(value));
  }
  return params;
}

/** One page of users, newest first. */
export async function getUsers(query: UserQuery): Promise<Page<AdminUser>> {
  return (await send(`/api/admin/users?${toParams(query)}`, { method: 'GET' })).json();
}

export async function getUser(id: string): Promise<AdminUserDetails> {
  return (await send(`/api/admin/users/${id}`, { method: 'GET' })).json();
}

/** A smaller plan switches off the later alert times; disabling signs the user out at once. */
export async function updateUser(id: string, change: UserChange): Promise<AdminUserDetails> {
  return (await send(`/api/admin/users/${id}`, { method: 'PUT', body: change })).json();
}

/** An activity entry with what the thing looked like before and after the change. */
export interface ActivityChange extends ActivityEntry {
  before: Record<string, unknown> | null;
  after: Record<string, unknown> | null;
}

/** One page of the audit log, newest first. `entityType` is company, role, user or job_api; left out means all. */
export async function getActivity(query: {
  entityType?: string;
  page: number;
  pageSize: number;
}): Promise<Page<ActivityChange>> {
  return (await send(`/api/admin/activity?${toParams(query)}`, { method: 'GET' })).json();
}

/**
 * One payment Razorpay reported. `userId` and `user` are null for a payment that matched no user; `email` is then
 * the payer's. `status` review means it was not applied to a plan and an admin should look at it.
 */
export interface Payment {
  id: string;
  at: string;
  userId: string | null;
  user: string | null;
  email: string | null;
  amountPaise: number;
  currency: string;
  status: 'captured' | 'review';
  plan: string | null;
  providerPaymentId: string;
  providerSubscriptionId: string | null;
}

/** One page of payments, newest first. `status` left out means all. */
/** One plan and period: what the user pays and where it goes, in paise. */
export interface PaymentSplitRow {
  plan: string;
  period: 'monthly' | 'yearly';
  pricePaise: number;
  taxablePaise: number;
  cgstPaise: number;
  sgstPaise: number;
  feePaise: number;
  keepPaise: number;
}

export interface PaymentSplit {
  /** True once a GSTIN is set. Before that the GST columns show what it would be. */
  gstCharged: boolean;
  feePaise: number;
  yearlyPriceMonths: number;
  rows: PaymentSplitRow[];
}

/** Where each payment goes: GST, Razorpay's fee and what is kept, for every paid plan and period. */
export async function getPaymentSplit(): Promise<PaymentSplit> {
  return (await send('/api/admin/payments/split', { method: 'GET' })).json();
}

/** The column groups of the users download. Name and email are always in. */
export const EXPORT_GROUPS = [
  { id: 'mobile', label: 'Mobile number' },
  { id: 'plan', label: 'Plan and payments' },
  { id: 'dates', label: 'Joined and last sign-in' },
  { id: 'preferences', label: 'Roles, cities and work mode' },
  { id: 'alerts', label: 'Alerts and times' },
  { id: 'unsubscribe', label: 'Unsubscribed on and why' },
  { id: 'feedback', label: 'Feedback' },
] as const;

export type ExportGroup = (typeof EXPORT_GROUPS)[number]['id'];

/** Every user as an Excel file. Needs the emailed code for users_export first. Returns the file and its name. */
export async function exportUsers(groups: ExportGroup[]): Promise<{ file: Blob; name: string }> {
  const response = await send(`/api/admin/users/export?columns=${groups.join(',')}`, { method: 'GET' });
  const disposition = response.headers.get('Content-Disposition') ?? '';
  const name = /filename="?([^";]+)"?/i.exec(disposition)?.[1] ?? 'fletchwisee-users.xlsx';
  return { file: await response.blob(), name };
}

export async function getPayments(query: {
  status?: Payment['status'];
  page: number;
  pageSize: number;
}): Promise<Page<Payment>> {
  return (await send(`/api/admin/payments?${toParams(query)}`, { method: 'GET' })).json();
}

/** One day in India time: emails sent by time of day, and jobs first seen. */
export interface InsightsDay {
  date: string;
  sentMorning: number;
  sentAfternoon: number;
  sentEvening: number;
  /** Emails a Premium user asked for with "Send me new jobs now". */
  sentOnDemand: number;
  jobsNew: number;
  /** New jobs that match at least one role. */
  jobsMatched: number;
  /** Captured payments that day, in paise. */
  revenuePaise: number;
  /** Accounts made that day. */
  signedUp?: number;
}

export interface Insights {
  period: number;
  from: string;
  to: string;
  /** Oldest first, every day of the period. */
  days: InsightsDay[];
  emails: {
    sent: number;
    failed: number;
    bounced: number;
    complained: number;
    /** From prepared to sent; null when nothing was sent. */
    averageSendDelaySeconds: number | null;
  };
  /** The newest run of each slot and day. */
  runs: { date: string; slot: 'morning' | 'afternoon' | 'evening'; status: FetchRun['status'] }[];
  /** Roles by the jobs of the period that match them. */
  topRoles: { name: string; count: number }[];
  /** Companies by open jobs now. */
  topCompanies: { name: string; count: number }[];
  signedUp: number;
  onboarded: number;
  revenue: {
    /** Captured payments in the period, in paise. */
    revenuePaise: number;
    payments: number;
    /** Payments that were not applied to a plan. */
    toReview: number;
    /** Users whose paid period has not ended, now. */
    paidUsers: number;
  };
}

/** The performance charts. `days` is 1 to 30. */
export async function getInsights(days: number): Promise<Insights> {
  return (await send(`/api/admin/insights?days=${days}`, { method: 'GET' })).json();
}

/** Runs a fetch slot now, in the background. The API refuses, with the reason, when it is not allowed. */
export async function runFetch(slot: FetchRun['slot']): Promise<{ message: string }> {
  return (await send('/api/admin/fetch-runs', { method: 'POST', body: { slot } })).json();
}

/** Prepares a fresh email for the slot of a failed one; the old one's jobs were released when it failed. */
export async function resendEmail(id: number): Promise<{ message: string }> {
  return (await send(`/api/admin/emails/${id}/resend`, { method: 'POST' })).json();
}

export interface LimitsAnswer {
  /** What applies now. */
  limits: ProfileLimits;
  /** What applies while nothing is changed. */
  defaults: ProfileLimits;
  /** The smallest value each limit may be set to. */
  min: ProfileLimits;
  /** The largest value each limit may be set to. */
  max: ProfileLimits;
}

/** How much a user may enter in the profile, with the range each value may be set to. */
export async function getLimits(): Promise<LimitsAnswer> {
  return (await send('/api/admin/limits', { method: 'GET' })).json();
}

/** Saves all four limits at once. Refused with the reason when one is out of range. */
export async function saveLimits(limits: ProfileLimits): Promise<LimitsAnswer> {
  return (await send('/api/admin/limits', { method: 'PUT', body: limits })).json();
}

export type JobApiCode = 'adzuna' | 'google_jobs' | 'jsearch' | 'bright_data' | BoardType;

/** A saved key. The API sends at most its last characters, never the key. */
export interface SavedKey {
  isSet: boolean;
  /** False when the server's encryption key was changed since, so it has to be entered again. */
  isReadable: boolean;
  ending: string | null;
}

export interface JobApi {
  code: JobApiCode;
  name: string;
  isEnabled: boolean;
  /** Null when the API has no app id. */
  appId: SavedKey | null;
  /** Null when it needs no key (the job boards). */
  apiKey: SavedKey | null;
  needsAppId: boolean;
  callsPerRun: number;
  monthlyLimit: number | null;
  callsThisMonth: number;
  defaultCallsPerRun: number;
  defaultMonthlyLimit: number | null;
  /** Every search word with every place. A run makes `callsPerRun` of them. */
  searchCount: number;
  openJobs: number;
  lastRunAt: string | null;
  lastStatus: 'ok' | 'failed' | 'limit' | null;
  lastError: string | null;
  lastCalls: number;
  lastJobs: number;
  lastNewJobs: number;
  consecutiveFailures: number;
}

/** What the job search APIs are asked for. */
export interface JobSearchValues {
  searchTerms: string[];
  /** Two letters, for Adzuna. */
  countries: string[];
  /** Place names, for the APIs that take them. */
  locations: string[];
  maxAgeDays: number;
  resultsPerPage: number;
  keepDays: number;
}

export interface NumberRange {
  min: number;
  max: number;
}

export interface JobSearchAnswer {
  settings: JobSearchValues;
  defaults: JobSearchValues;
  ranges: Record<
    | 'searchTerms'
    | 'locations'
    | 'maxAgeDays'
    | 'resultsPerPage'
    | 'keepDays'
    | 'callsPerRun'
    | 'monthlyLimit',
    NumberRange
  > & { countries: string[] };
  apis: JobApi[];
  runsPerDay: number;
}

/** The job search APIs and what they search for. */
export async function getJobSearch(): Promise<JobSearchAnswer> {
  return (await send('/api/admin/job-search', { method: 'GET' })).json();
}

/** Saves all values at once. Refused with the reason when one is not valid. */
export async function saveJobSearch(values: JobSearchValues): Promise<JobSearchAnswer> {
  return (await send('/api/admin/job-search', { method: 'PUT', body: values })).json();
}

/** Changes only what is given. An empty key removes the saved one, and a monthly limit of 0 the limit. */
export async function saveJobApi(
  code: JobApiCode,
  changes: {
    isEnabled?: boolean;
    callsPerRun?: number;
    monthlyLimit?: number;
    appId?: string;
    apiKey?: string;
  }
): Promise<JobSearchAnswer> {
  return (await send(`/api/admin/job-apis/${code}`, { method: 'PUT', body: changes })).json();
}

export interface ReadableKey {
  code: JobApiCode;
  appId: string | null;
  apiKey: string | null;
}

export async function sendKeyCode(): Promise<{ email: string }> {
  return (await send('/api/admin/job-apis/keys/code', { method: 'POST', timeout: 60_000 })).json();
}

export async function readKeys(code: string): Promise<ReadableKey[]> {
  return (await send('/api/admin/job-apis/keys', { method: 'POST', body: { code } })).json();
}

export interface JobApiTest {
  works: boolean;
  /** What was searched, for example "software developer in IN". */
  search: string;
  jobs: number;
  /** Jobs whose title matches a role. */
  matching: number;
  error: string | null;
  callsThisMonth: number;
}

/** One search with the saved keys, without storing anything. */
export async function testJobApi(code: JobApiCode): Promise<JobApiTest> {
  // These APIs can be slow, and the server tries again.
  return (await send(`/api/admin/job-apis/${code}/test`, { method: 'POST', timeout: 200_000 })).json();
}
