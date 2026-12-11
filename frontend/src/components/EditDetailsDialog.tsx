import { useState } from 'react';
import type { OnboardingRecord } from '../lib/onboarding';
import { Dialog } from './Dialog';
import { JobPreferencesStep, type JobPreferencesData } from './JobPreferencesStep';
import { PersonalDetailsCard, type UserProfileData } from './PersonalDetailsCard';
import { SkillsCompaniesStep, type SkillsCompaniesData } from './SkillsCompaniesStep';

/** The onboarding forms that can be opened again from the profile tab. */
export type EditableSection = 'personal' | 'preferences' | 'skills';

export type DetailsChanges = Pick<OnboardingRecord, 'profile' | 'preferences' | 'skillsCompanies'>;

interface EditDetailsDialogProps {
  section: EditableSection;
  profile: UserProfileData;
  roles: string[];
  jobPreferences: JobPreferencesData;
  skillsCompanies: SkillsCompaniesData;
  /** Called with the valid, edited answers. Returns false if they could not be saved. */
  onSave: (changes: DetailsChanges) => Promise<boolean>;
  onClose: () => void;
}

const HEADING_IDS: Record<EditableSection, string> = {
  personal: 'personal-details-heading',
  preferences: 'job-preferences-heading',
  skills: 'skills-companies-heading',
};

/**
 * Edits saved answers with the same forms, and so the same rules, as onboarding.
 * Works on a copy: Cancel leaves the saved answers as they were. Stays open if saving fails.
 */
export function EditDetailsDialog({
  section,
  profile,
  roles,
  jobPreferences,
  skillsCompanies,
  onSave,
  onClose,
}: EditDetailsDialogProps) {
  const [profileDraft, setProfileDraft] = useState(profile);
  const [preferencesDraft, setPreferencesDraft] = useState(jobPreferences);
  const [skillsDraft, setSkillsDraft] = useState(skillsCompanies);

  const [isSaving, setIsSaving] = useState(false);

  const save = async (changes: DetailsChanges) => {
    setIsSaving(true);
    if (await onSave(changes)) onClose();
    else setIsSaving(false);
  };

  return (
    <Dialog
      labelledBy={HEADING_IDS[section]}
      onClose={onClose}
      dismissible={false}
      className="max-w-[640px] px-5 py-6 sm:px-8 sm:py-7"
    >
      <div aria-busy={isSaving} className="dim-while-busy">
        {section === 'personal' && (
          <PersonalDetailsCard
            profile={profileDraft}
            onChange={setProfileDraft}
            onComplete={(completed) => save({ profile: completed })}
            onCancel={onClose}
          />
        )}
        {section === 'preferences' && (
          <JobPreferencesStep
            editing
            roles={roles}
            data={preferencesDraft}
            onChange={setPreferencesDraft}
            onBack={onClose}
            onNext={(completed) => save({ preferences: completed })}
          />
        )}
        {section === 'skills' && (
          <SkillsCompaniesStep
            editing
            data={skillsDraft}
            onChange={setSkillsDraft}
            onBack={onClose}
            onNext={(completed) => save({ skillsCompanies: completed })}
          />
        )}
      </div>
    </Dialog>
  );
}
