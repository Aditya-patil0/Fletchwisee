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
  /** True if the alerts are off because the user unsubscribed from an email. */
  unsubscribed?: boolean;
}

/** The highest onboarding step these answers complete, or -1 for none. */
export function getMaxCompletedStep(saved: OnboardingRecord): number {
  if (saved.alerts) return 5; // the last step has no answers, so this means everything is done
  if (saved.selectedPlan) return 3;
  if (saved.skillsCompanies) return 2;
  if (saved.preferences) return 1;
  return saved.profile ? 0 : -1;
}
