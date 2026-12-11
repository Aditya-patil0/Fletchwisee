import type { AlertsPreferencesData } from '../components/AlertsStep';
import type { PlanId } from '../components/ChoosePlanStep';
import type { JobPreferencesData } from '../components/JobPreferencesStep';
import type { UserProfileData } from '../components/PersonalDetailsCard';
import type { SkillsCompaniesData } from '../components/SkillsCompaniesStep';

/**
 * MOCK onboarding store: keeps each user's answers in this browser's localStorage, keyed by email.
 * Nothing is sent to the API. Replace with API calls when the profile endpoint exists.
 * See docs/frontend.md.
 */
export interface OnboardingRecord {
  profile?: UserProfileData;
  preferences?: JobPreferencesData;
  skillsCompanies?: SkillsCompaniesData;
  selectedPlan?: PlanId;
  alerts?: AlertsPreferencesData;
  /** False when the user paused alerts in the dashboard. Missing means on. */
  alertsEnabled?: boolean;
}

const ONBOARDING_KEY = 'fletchwise_onboarding_v4';

function readAll(): Record<string, OnboardingRecord> {
  try {
    const raw = window.localStorage.getItem(ONBOARDING_KEY);
    return raw ? (JSON.parse(raw) as Record<string, OnboardingRecord>) : {};
  } catch {
    // Storage blocked or data unreadable: treat as a new user.
    return {};
  }
}

export function loadOnboarding(email: string): OnboardingRecord | null {
  return readAll()[email.toLowerCase()] ?? null;
}

/** Deletes everything saved for this user. Returns false if the browser refused. */
export function deleteOnboarding(email: string): boolean {
  try {
    const all = readAll();
    delete all[email.toLowerCase()];
    window.localStorage.setItem(ONBOARDING_KEY, JSON.stringify(all));
    return true;
  } catch {
    return false;
  }
}

/**
 * Merges `changes` into the user's saved record, so each step saves only its own part.
 * Returns false if the browser refused to save, for example when a large photo exceeds the quota.
 */
export function saveOnboarding(email: string, changes: OnboardingRecord): boolean {
  try {
    const all = readAll();
    const key = email.toLowerCase();
    all[key] = { ...all[key], ...changes };
    window.localStorage.setItem(ONBOARDING_KEY, JSON.stringify(all));
    return true;
  } catch {
    return false;
  }
}
