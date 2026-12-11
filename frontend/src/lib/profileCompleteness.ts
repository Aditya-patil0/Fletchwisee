import type { JobPreferencesData } from '../components/JobPreferencesStep';
import type { UserProfileData } from '../components/PersonalDetailsCard';
import type { SkillsCompaniesData } from '../components/SkillsCompaniesStep';
import { isResumeEnabled } from './features';

const RESUME_POINTS = 15;

/**
 * Profile score up to 100. The resume counts most; when resumes are switched off, the other answers
 * are scaled up so that 100 can still be reached.
 */
export function getProfileCompleteness(
  profile: UserProfileData,
  preferences: JobPreferencesData,
  skills: SkillsCompaniesData
): number {
  let score = 45;
  if (profile.fullName.trim()) score += 8;
  if (profile.phoneNumber.trim()) score += 7;
  if (profile.city.trim()) score += 5;
  if (profile.linkedinUrl.trim()) score += 5;
  if (preferences.primaryRole) score += 5;
  if (skills.skills.length >= 3) score += 5;
  if (skills.dreamCompanies.length > 0) score += 5;
  if (!isResumeEnabled()) return Math.round((score / (100 - RESUME_POINTS)) * 100);
  if (skills.resume) score += RESUME_POINTS;
  return score;
}
