import { useState } from 'react';
import type { OnboardingRecord } from '../lib/onboarding';
import { Dialog } from './Dialog';
import { JobPreferencesStep, type JobPreferencesData } from './JobPreferencesStep';
import { PersonalDetailsCard, type UserProfileData } from './PersonalDetailsCard';
import { SkillsCompaniesStep, type SkillsCompaniesData } from './SkillsCompaniesStep';

/** The onboarding forms that can be opened again from the profile tab. */
export type EditableSection = 'personal' | 'preferences' | 'skills';

export type DetailsChanges = Pick<
  OnboardingRecord,
  'profile' | 'preferences' | 'skillsCompanies'
>;

interface EditDetailsDialogProps {
  section: EditableSection;
  profile: UserProfileData;
  jobPreferences: JobPreferencesData;
  skillsCompanies: SkillsCompaniesData;
  /** Called with the valid, edited answers. */
  onSave: (changes: DetailsChanges) => void;
  onClose: () => void;
}

const HEADING_IDS: Record<EditableSection, string> = {
  personal: 'personal-details-heading',
  preferences: 'job-preferences-heading',
  skills: 'skills-companies-heading',
};

/**
 * Edits saved answers with the same forms, and so the same rules, as onboarding.
 * Works on a copy: Cancel leaves the saved answers as they were.
 */
export function EditDetailsDialog({
  section,
  profile,
  jobPreferences,
  skillsCompanies,
  onSave,
  onClose,
}: EditDetailsDialogProps) {
  const [profileDraft, setProfileDraft] = useState(profile);
  const [preferencesDraft, setPreferencesDraft] = useState(jobPreferences);
  const [skillsDraft, setSkillsDraft] = useState(skillsCompanies);

  return (
    <Dialog
      labelledBy={HEADING_IDS[section]}
      onClose={onClose}
      dismissible={false}
      className="max-w-[640px] px-5 py-6 sm:px-8 sm:py-7"
    >
      {section === 'personal' && (
        <PersonalDetailsCard
          profile={profileDraft}
          onChange={setProfileDraft}
          onComplete={(completed) => onSave({ profile: completed })}
          onCancel={onClose}
        />
      )}
      {section === 'preferences' && (
        <JobPreferencesStep
          editing
          data={preferencesDraft}
          onChange={setPreferencesDraft}
          onBack={onClose}
          onNext={(completed) => onSave({ preferences: completed })}
        />
      )}
      {section === 'skills' && (
        <SkillsCompaniesStep
          editing
          data={skillsDraft}
          onChange={setSkillsDraft}
          onBack={onClose}
          onNext={(completed) => onSave({ skillsCompanies: completed })}
        />
      )}
    </Dialog>
  );
}
