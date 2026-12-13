import type { AlertsPreferencesData } from '../components/AlertsStep';
import type { PlanId } from '../components/ChoosePlanStep';
import type { JobPreferencesData } from '../components/JobPreferencesStep';
import type { UserProfileData } from '../components/PersonalDetailsCard';
import type { SkillsCompaniesData } from '../components/SkillsCompaniesStep';

/** The answers of a user. Each part is there once its onboarding step is complete. */
export interface OnboardingRecord {
  profile?: UserProfileData;
  preferences?: JobPreferencesData;
  skillsCompanies?: SkillsCompaniesData;
  selectedPlan?: PlanId;
  alerts?: AlertsPreferencesData;
  /** False when the user paused alerts in the dashboard. Missing means on. */
  alertsEnabled?: boolean;
}

/** The highest onboarding step these answers complete, or -1 for none. */
export function getMaxCompletedStep(saved: OnboardingRecord): number {
  if (saved.alerts) return 5; // the last step has no answers, so this means everything is done
  if (saved.selectedPlan) return 3;
  if (saved.skillsCompanies) return 2;
  if (saved.preferences) return 1;
  return saved.profile ? 0 : -1;
}

/*
 * The sample user exists in local development only and has no account, so this browser keeps their
 * answers. Everyone else's are saved by the API.
 */
const SAMPLE_KEY = 'fletchwise_sample_v1';

export function loadSampleAnswers(): OnboardingRecord {
  try {
    return JSON.parse(window.localStorage.getItem(SAMPLE_KEY) ?? '{}') as OnboardingRecord;
  } catch {
    return {}; // storage blocked or data unreadable: start again
  }
}

export function saveSampleAnswers(changes: OnboardingRecord): void {
  try {
    const answers = { ...loadSampleAnswers(), ...changes };
    window.localStorage.setItem(SAMPLE_KEY, JSON.stringify(answers));
  } catch {
    // Storage is blocked. The answers still work until the page is reloaded.
  }
}

export function deleteSampleAnswers(): void {
  try {
    window.localStorage.removeItem(SAMPLE_KEY);
  } catch {
    // Storage is blocked, so there is nothing to delete.
  }
}
