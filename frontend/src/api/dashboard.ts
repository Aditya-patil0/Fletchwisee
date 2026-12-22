import type { AlertSlot } from '../components/AlertsStep';
import type { WorkMode } from '../components/JobPreferencesStep';
import { FREE_PLAN_ALERTS } from '../data/alertOptions';
import { COUNTRY_DIAL_CODES } from '../data/locations';
import { setPlanLimits, type PlanLimits } from '../data/plans';
import { setProfileLimits, type ProfileLimits } from '../data/limits';
import type { DashboardJob } from '../data/dashboardJobs';
import { COMPANY_TYPES, type CompanyTypeId } from '../data/skillsAndCompanies';
import { logoDomainFor } from '../lib/companyLogo';
import { formatTimeAgo } from '../lib/timeAgo';
import type { OnboardingRecord } from '../lib/onboarding';
import type { CurrentUser } from './auth';
import { send } from './client';

/** An email that was sent to the user. */
export interface RecentAlert {
  id: number;
  /** `on_demand` for an email the user asked for (Premium). */
  slot: AlertSlot | 'on_demand';
  sentAt: string;
  jobCount: number;
}

/** What can be bought, and the paid plan that is running. */
export interface Billing {
  /** Plans that can be bought monthly now. Empty while payments are not set up. */
  availablePlans: string[];
  /** Plans that can also be bought for a year. */
  availableYearlyPlans?: string[];
  /** A year costs this many months of the monthly price. */
  yearlyPriceMonths?: number;
  /** Every active plan with its price and limits, from the `plans` table. Kept in `data/plans.ts`. */
  plans?: PlanLimits[];
  subscription: {
    plan: string;
    /** A cancelled plan runs to the end of the period that was paid for. */
    status: 'active' | 'past_due' | 'cancelled';
    periodEnd: string;
    cancelAtPeriodEnd: boolean;
    /** How often it renews. */
    period?: 'monthly' | 'yearly';
  } | null;
}

export const NO_BILLING: Billing = { availablePlans: [], subscription: null };

/** Everything the app shows after sign-in. One call loads all of it. */
export interface Dashboard {
  user: CurrentUser;
  /** The answers saved so far. A part that is missing was not filled in yet. */
  saved: OnboardingRecord;
  /** Names of the roles the user can choose from. */
  roles: string[];
  jobs: DashboardJob[];
  /** True if more jobs match than `jobs` holds. */
  hasMoreJobs: boolean;
  hasMoreOtherJobs: boolean;
  recentAlerts: RecentAlert[];
  billing: Billing;
  /** True while an on-demand email was asked for and has not been sent yet. */
  onDemandPending: boolean;
}

interface ApiJob {
  id: number;
  title: string;
  company: string;
  /** "other" for a company a job search API brought, which users cannot choose. */
  companyType: CompanyTypeId | 'other';
  location: string | null;
  workMode: string;
  url: string;
  summary: string | null;
  postedAt: string;
  /** Where it was found, for example "greenhouse" or "adzuna". */
  source?: string;
  /** The company's website from the Catalog, if an admin entered one. */
  companyWebsite?: string | null;
  matches: boolean;
  saved: boolean;
  applied: boolean;
}

/** The answer of the API. See `Dashboard.cs`. */
interface ApiDashboard {
  user: CurrentUser;
  profile: {
    fullName: string;
    phone: string | null;
    phoneCountry: string;
    phoneOnWhatsApp: boolean;
    city: string;
    linkedinUrl: string | null;
    photo: string | null;
  } | null;
  preferences: {
    primaryRole: string;
    secondaryRole: string | null;
    workModes: string[];
    locations: string[];
  } | null;
  skills: {
    skills: string[];
    experience: string;
    companyTypes: CompanyTypeId[];
    dreamCompanies: string[];
    qualification: string;
  } | null;
  alertsEnabled: boolean;
  /** True if the alerts are off because the user unsubscribed from an email. */
  unsubscribed?: boolean;
  /** The alert times that are switched on, earliest first. */
  alertSlots?: AlertSlot[];
  roles: string[];
  jobs: ApiJob[];
  hasMoreJobs: boolean;
  otherJobs?: ApiJob[];
  hasMoreOtherJobs?: boolean;
  recentAlerts: RecentAlert[];
  billing?: Billing;
  onDemandPending?: boolean;
  /** How much the profile forms accept. Older answers do not have it. */
  limits?: ProfileLimits;
}

const WORK_MODES: Record<string, WorkMode> = {
  remote: 'Remote',
  hybrid: 'Hybrid',
  onsite: 'Onsite',
};

const getDialCode = (iso: string) =>
  COUNTRY_DIAL_CODES.find((country) => country.iso === iso)?.dial ?? '';

function getMonogram(company: string): string {
  const words = company.split(/\s+/).filter(Boolean);
  return (words.length > 1 ? words[0][0] + words[1][0] : company.slice(0, 2)).toUpperCase();
}

function toJob(job: ApiJob): DashboardJob {
  return {
    id: String(job.id),
    monogram: getMonogram(job.company),
    title: job.title,
    company: job.company,
    // Job boards write "Pune, India".
    city: job.location?.split(',')[0].trim() || 'Location not given',
    workMode: WORK_MODES[job.workMode],
    postedAgo: formatTimeAgo(job.postedAt),
    postedAt: job.postedAt,
    logoDomain: logoDomainFor(job.companyWebsite, job.url),
    category: COMPANY_TYPES.find((type) => type.id === job.companyType)?.label ?? 'Other',
    summary: job.summary ?? '',
    // The address comes from a job board, so do not open anything but a web page.
    applyUrl: /^https?:\/\//i.test(job.url) ? job.url : undefined,
    fromAdzuna: job.source === 'adzuna',
    isMatch: job.matches,
    isSaved: job.saved,
    isApplied: job.applied,
  };
}

const toOtherJob = (job: ApiJob): DashboardJob => ({ ...toJob(job), isOther: true });

export function addJobs(known: DashboardJob[], added: DashboardJob[]): DashboardJob[] {
  const knownIds = new Set(known.map((job) => job.id));
  const otherIds = new Set(added.filter((job) => job.isOther).map((job) => job.id));
  return [
    ...known.map((job) => (otherIds.has(job.id) ? { ...job, isOther: true } : job)),
    ...added.filter((job) => !knownIds.has(job.id)),
  ];
}

/** Turns the answer of the API into what the screens use. */
export async function readDashboard(response: Response): Promise<Dashboard> {
  const { user, profile, preferences, skills, alertsEnabled, unsubscribed, alertSlots, jobs, otherJobs, ...rest } =
    (await response.json()) as ApiDashboard;
  setPlanLimits(rest.billing?.plans);
  setProfileLimits(rest.limits);
  return {
    user,
    saved: {
      profile: profile
        ? {
            fullName: profile.fullName,
            email: user.email,
            countryIso: profile.phoneCountry,
            phoneNumber: (profile.phone ?? '').slice(getDialCode(profile.phoneCountry).length),
            city: profile.city,
            isWhatsApp: profile.phoneOnWhatsApp,
            linkedinUrl: profile.linkedinUrl ?? '',
            photoDataUrl: profile.photo,
          }
        : undefined,
      preferences: preferences
        ? {
            primaryRole: preferences.primaryRole,
            secondaryRole: preferences.secondaryRole ?? '',
            workModes: preferences.workModes.map((mode) => WORK_MODES[mode]),
            preferredLocations: preferences.locations,
          }
        : undefined,
      // The API does not store resumes yet.
      skillsCompanies: skills ? { ...skills, resume: null } : undefined,
      selectedPlan: user.onboardingCompleted ? user.plan : undefined,
      alerts: user.onboardingCompleted
        ? { channels: ['email'], slots: alertSlots?.length ? alertSlots : FREE_PLAN_ALERTS.slots }
        : undefined,
      alertsEnabled,
      unsubscribed,
    },
    jobs: addJobs(jobs.map(toJob), (otherJobs ?? []).map(toOtherJob)),
    ...rest,
    hasMoreOtherJobs: rest.hasMoreOtherJobs ?? false,
    billing: rest.billing ?? NO_BILLING,
    onDemandPending: rest.onDemandPending ?? false,
  };
}

/** Loads the dashboard, or returns null without a session or if the API cannot be reached. */
export async function getDashboard(): Promise<Dashboard | null> {
  try {
    return await readDashboard(await send('/api/dashboard', { method: 'GET' }));
  } catch {
    return null;
  }
}

export async function getMoreJobs(
  matches: boolean,
  skip: number
): Promise<{ jobs: DashboardJob[]; hasMore: boolean }> {
  const response = await send(`/api/jobs?matches=${matches}&skip=${skip}`, { method: 'GET' });
  const { jobs, hasMore } = (await response.json()) as { jobs: ApiJob[]; hasMore: boolean };
  return { jobs: jobs.map(matches ? toJob : toOtherJob), hasMore };
}

/** Saves the given parts and returns the new dashboard: other preferences match other jobs. */
export async function saveDetails(changes: OnboardingRecord): Promise<Dashboard> {
  const { profile, preferences, skillsCompanies: skills, alerts } = changes;
  return readDashboard(
    await send('/api/me/details', {
      method: 'PUT',
      body: {
        profile: profile && {
          fullName: profile.fullName,
          phone: getDialCode(profile.countryIso) + profile.phoneNumber.replace(/\D/g, ''),
          phoneCountry: profile.countryIso,
          phoneOnWhatsApp: profile.isWhatsApp,
          city: profile.city,
          linkedinUrl: profile.linkedinUrl,
          photo: profile.photoDataUrl,
        },
        preferences: preferences && {
          primaryRole: preferences.primaryRole,
          secondaryRole: preferences.secondaryRole,
          workModes: preferences.workModes.map((mode) => mode.toLowerCase()),
          locations: preferences.preferredLocations,
        },
        skills: skills && {
          skills: skills.skills,
          experience: skills.experience,
          companyTypes: skills.companyTypes,
          dreamCompanies: skills.dreamCompanies,
          qualification: skills.qualification,
        },
        alertSlots: alerts?.slots,
      },
    })
  );
}

/** Pauses or resumes all alerts. */
export async function setAlertsEnabled(enabled: boolean): Promise<void> {
  await send('/api/me/alerts', { method: 'PUT', body: { enabled } });
}

/**
 * Asks for an email with the new matching jobs now (Premium). Returns the API's message. The email itself is prepared
 * and sent by the workers, usually within two minutes, and only if there are new jobs.
 */
export async function requestAlertNow(): Promise<string> {
  const { message } = (await (await send('/api/me/alerts/now', { method: 'POST' })).json()) as {
    message: string;
  };
  return message;
}

export async function markJob(
  id: string,
  marks: { saved: boolean; applied: boolean }
): Promise<void> {
  await send(`/api/me/jobs/${id}`, { method: 'PUT', body: marks });
}

/** Deletes the account with all its data, and ends the session. */
export async function deleteAccount(): Promise<void> {
  await send('/api/me', { method: 'DELETE' });
}
