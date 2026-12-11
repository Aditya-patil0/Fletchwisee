import type { JobPreferencesData } from '../components/JobPreferencesStep';
import type { UserProfileData } from '../components/PersonalDetailsCard';
import type { SkillsCompaniesData } from '../components/SkillsCompaniesStep';

/** Profile score from 45 (account only) to 100. The resume counts most. */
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
  if (skills.resume) score += 15;
  return score;
}
