import React, { useCallback, useState } from 'react';
import {
  Bell,
  ChevronRight,
  CreditCard,
  Download,
  FileText,
  Link2,
  Mail,
  MapPin,
  Pencil,
  Phone,
  Trash2,
} from 'lucide-react';
import { COUNTRY_DIAL_CODES } from '../data/locations';
import { COMPANY_TYPES } from '../data/skillsAndCompanies';
import { downloadJson } from '../lib/download';
import { isResumeEnabled } from '../lib/features';
import { getProfileCompleteness } from '../lib/profileCompleteness';
import { getDashboardStyles, type Theme } from '../lib/theme';
import type { PlanId } from './ChoosePlanStep';
import type { DashboardTab } from './DashboardSidebar';
import { Dialog } from './Dialog';
import { EditDetailsDialog, type DetailsChanges, type EditableSection } from './EditDetailsDialog';
import type { JobPreferencesData } from './JobPreferencesStep';
import type { UserProfileData } from './PersonalDetailsCard';
import type { SkillsCompaniesData } from './SkillsCompaniesStep';
import { UserAvatar } from './UserAvatar';

interface DashboardProfileTabProps {
  theme: Theme;
  profile: UserProfileData;
  /** Names of the roles to choose from. */
  roles: string[];
  jobPreferences: JobPreferencesData;
  skillsCompanies: SkillsCompaniesData;
  plan: PlanId;
  alertsEnabled: boolean;
  /** Returns false if the changes could not be saved. */
  onDetailsChange: (changes: DetailsChanges) => Promise<boolean>;
  onSelectTab: (tab: DashboardTab) => void;
  onDeleteAccount: () => Promise<void>;
}

const PLAN_NAMES: Record<PlanId, string> = { free: 'Free', pro: 'Pro', premium: 'Premium' };

/** Cities are saved as "Pune, Maharashtra"; the profile shows only the first part. */
const shortCity = (city: string) => city.split(',')[0].trim();

/** Profile tab: review and edit the onboarding answers, download them, or delete the account. */
export function DashboardProfileTab({
  theme,
  profile,
  roles,
  jobPreferences,
  skillsCompanies,
  plan,
  alertsEnabled,
  onDetailsChange,
  onSelectTab,
  onDeleteAccount,
}: DashboardProfileTabProps) {
  const isLight = theme === 'light';
  const { panel, mutedText } = getDashboardStyles(theme);
  const [editing, setEditing] = useState<EditableSection | null>(null);
  const [confirmingDelete, setConfirmingDelete] = useState(false);
  const [isDeleting, setIsDeleting] = useState(false);
  const closeConfirm = useCallback(() => setConfirmingDelete(false), []);

  const dialCode = COUNTRY_DIAL_CODES.find((c) => c.iso === profile.countryIso)?.dial ?? '';
  const companyTypes = skillsCompanies.companyTypes.map(
    (id) => COMPANY_TYPES.find((type) => type.id === id)?.label ?? id
  );

  const completeness = getProfileCompleteness(profile, jobPreferences, skillsCompanies);
  const phone = `${dialCode} ${profile.phoneNumber}`.trim();
  const linkedin = profile.linkedinUrl.trim().replace(/^https?:\/\/(www\.)?/i, '').replace(/\/$/, '');
  const roleNames = [jobPreferences.primaryRole, jobPreferences.secondaryRole].filter(Boolean);
  const line = isLight ? 'border-[#E6E1FA]' : 'border-white/[0.08]';
  const accent = isLight ? 'text-[#4F46E5]' : 'text-[#B5A5FF]';

  const contacts = [
    { icon: Mail, text: profile.email },
    { icon: Phone, text: phone && profile.isWhatsApp ? `${phone} (WhatsApp)` : phone },
    { icon: MapPin, text: shortCity(profile.city) },
    { icon: Link2, text: linkedin },
  ].filter(({ text }) => text);

  const account = [
    {
      title: 'Plan',
      summary: PLAN_NAMES[plan],
      icon: CreditCard,
      onOpen: () => onSelectTab('plan'),
    },
    {
      title: 'Alerts',
      summary: alertsEnabled ? 'On' : 'Paused',
      icon: Bell,
      onOpen: () => onSelectTab('alerts'),
    },
    ...(isResumeEnabled()
      ? [
          {
            title: 'Resume',
            summary: skillsCompanies.resume?.name ?? 'Not added',
            icon: FileText,
            onOpen: () => onSelectTab('resume'),
          },
        ]
      : []),
  ];

  const handleDelete = async () => {
    setIsDeleting(true);
    await onDeleteAccount();
    setIsDeleting(false); // only matters if it failed, because otherwise this page is gone
  };

  const handleDownload = () =>
    downloadJson('fletchwisee-data.json', {
      exportedAt: new Date().toISOString(),
      profile,
      jobPreferences,
      skillsCompanies,
      plan,
      alertsEnabled,
    });

  const sectionTitle = (title: string, section: EditableSection, label: string) => (
    <div className="flex items-center justify-between gap-3">
      <h2 className="text-[15px] font-extrabold tracking-[-0.015em]">{title}</h2>
      <button
        type="button"
        aria-label={label}
        onClick={() => setEditing(section)}
        className={`inline-flex cursor-pointer items-center gap-1.5 rounded-lg px-2 py-1 text-[12.5px] font-semibold hover:bg-[#7C5CFF]/10 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] ${accent}`}
      >
        <Pencil aria-hidden="true" className="h-3.5 w-3.5" />
        Edit
      </button>
    </div>
  );

  const fact = (label: string, value: React.ReactNode) => (
    <div className="grid gap-1 sm:grid-cols-[140px_1fr] sm:gap-4">
      <dt className={`text-[12.5px] sm:pt-1 ${mutedText}`}>{label}</dt>
      <dd className="min-w-0 text-[13.5px] font-semibold sm:pt-0.5">{value}</dd>
    </div>
  );

  const tags = (values: string[]) => (
    <ul className="flex flex-wrap gap-1.5">
      {values.map((value) => (
        <li
          key={value}
          className={`rounded-full px-3 py-1 text-[12.5px] font-semibold ${
            isLight ? 'bg-[#EEEAFE] text-[#3F33B5]' : 'bg-[#7C5CFF]/18 text-[#D9D0FF]'
          }`}
        >
          {value}
        </li>
      ))}
    </ul>
  );

  return (
    <div className="mx-auto w-full max-w-[1060px]">
      <div className={`overflow-hidden rounded-[20px] border backdrop-blur-sm ${panel}`}>
        <div
          aria-hidden="true"
          className="relative h-[92px] overflow-hidden bg-gradient-to-r from-[#5833D1] via-[#9C3CC0] to-[#C2410C] sm:h-[100px]"
        >
          <span className="absolute -top-24 right-[8%] h-[260px] w-[260px] rounded-full border border-white/15" />
          <span className="absolute -top-14 right-[14%] h-[180px] w-[180px] rounded-full border border-white/15" />
        </div>

        <header className="relative px-5 pb-5 sm:px-8">
          <UserAvatar
            name={profile.fullName}
            photoDataUrl={profile.photoDataUrl}
            className={`-mt-[46px] h-[92px] w-[92px] text-[30px] outline-4 ${
              isLight ? 'outline-white' : 'outline-[#1E1432]'
            }`}
          />
          <div className="mt-3 flex flex-wrap items-end justify-between gap-x-8 gap-y-4">
            <div className="min-w-0">
              <h1 className="text-[24px] leading-tight font-extrabold tracking-[-0.025em] break-words sm:text-[27px]">
                {profile.fullName}
              </h1>
              <p className={`mt-1 text-[14px] font-semibold ${accent}`}>
                {[jobPreferences.primaryRole, skillsCompanies.experience].filter(Boolean).join(' · ')}
              </p>
            </div>
            <div className="w-full sm:w-[230px]">
              <div className="flex items-baseline justify-between text-[12.5px]">
                <span className={mutedText}>Profile complete</span>
                <span className="font-extrabold tabular-nums">{completeness}%</span>
              </div>
              <div
                aria-hidden="true"
                className={`mt-1.5 h-1.5 overflow-hidden rounded-full ${
                  isLight ? 'bg-[#E7E2FA]' : 'bg-white/10'
                }`}
              >
                <div
                  className="h-full rounded-full bg-gradient-to-r from-[#3B82F6] to-[#8B5CF6]"
                  style={{ width: `${completeness}%` }}
                />
              </div>
            </div>
          </div>
          <div className="mt-4 flex flex-wrap items-center gap-x-5 gap-y-2">
            <ul className={`flex min-w-0 flex-wrap gap-x-5 gap-y-2 text-[13px] ${mutedText}`}>
              {contacts.map(({ icon: Icon, text }) => (
                <li key={text} className="flex min-w-0 items-center gap-1.5">
                  <Icon aria-hidden="true" className="h-3.5 w-3.5 shrink-0" />
                  <span className="min-w-0 break-all">{text}</span>
                </li>
              ))}
            </ul>
            <button
              type="button"
              onClick={() => setEditing('personal')}
              className={`inline-flex cursor-pointer items-center gap-1.5 rounded-lg px-2 py-1 text-[12.5px] font-semibold hover:bg-[#7C5CFF]/10 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] ${accent}`}
            >
              <Pencil aria-hidden="true" className="h-3.5 w-3.5" />
              Edit personal details
            </button>
          </div>
        </header>

        <div className={`grid border-t lg:grid-cols-[1fr_290px] ${line}`}>
          <div className="min-w-0 px-5 sm:px-8">
            <section aria-label="Job preferences" className="py-5">
              {sectionTitle('Looking for', 'preferences', 'Edit job preferences')}
              <dl className="mt-3.5 space-y-3">
                {fact('Roles', tags(roleNames))}
                {fact('Work mode', tags(jobPreferences.workModes))}
                {jobPreferences.preferredLocations.length > 0 &&
                  fact('Cities', tags(jobPreferences.preferredLocations.map(shortCity)))}
              </dl>
            </section>
            <section aria-label="Skills and companies" className={`border-t py-5 ${line}`}>
              {sectionTitle('Skills and companies', 'skills', 'Edit skills and companies')}
              <dl className="mt-3.5 space-y-3">
                {fact('Top skills', tags(skillsCompanies.skills))}
                {fact('Company types', tags(companyTypes))}
                {fact(
                  'Dream companies',
                  skillsCompanies.dreamCompanies.length > 0 ? (
                    tags(skillsCompanies.dreamCompanies)
                  ) : (
                    <span className={`font-normal ${mutedText}`}>None added</span>
                  )
                )}
                {fact('Qualification', skillsCompanies.qualification)}
              </dl>
            </section>
          </div>

          <aside
            aria-label="Account"
            className={`flex flex-col gap-6 border-t px-5 py-5 sm:px-8 lg:border-t-0 lg:border-l lg:px-6 ${line}`}
          >
            <div>
              <h2 className="text-[15px] font-extrabold tracking-[-0.015em]">Account</h2>
              <ul className="-mx-2 mt-2">
                {account.map(({ title, summary, icon: Icon, onOpen }) => (
                  <li key={title}>
                    <button
                      type="button"
                      onClick={onOpen}
                      className="group flex w-full cursor-pointer items-center gap-3 rounded-[10px] px-2 py-2.5 text-left text-[13.5px] hover:bg-[#7C5CFF]/10 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF]"
                    >
                      <Icon aria-hidden="true" className={`h-4 w-4 shrink-0 ${accent}`} />
                      <span className="flex-1 font-semibold">{title}</span>
                      <span className={`min-w-0 truncate ${mutedText}`}>{summary}</span>
                      <ChevronRight
                        aria-hidden="true"
                        className={`h-4 w-4 shrink-0 transition-transform group-hover:translate-x-0.5 ${mutedText}`}
                      />
                    </button>
                  </li>
                ))}
              </ul>
            </div>
            <div className="-mx-2 flex flex-col items-start gap-1 lg:mt-auto">
              <button
                type="button"
                onClick={handleDownload}
                className={`inline-flex cursor-pointer items-center gap-2 rounded-lg px-2 py-1.5 text-[12.5px] font-semibold hover:bg-[#7C5CFF]/10 ${mutedText}`}
              >
                <Download aria-hidden="true" className="h-4 w-4" />
                Download my data
              </button>
              <button
                type="button"
                onClick={() => setConfirmingDelete(true)}
                className={`inline-flex cursor-pointer items-center gap-2 rounded-lg px-2 py-1.5 text-[12.5px] font-semibold hover:bg-[#EF4444]/10 ${
                  isLight ? 'text-[#DC2626]' : 'text-[#F87171]'
                }`}
              >
                <Trash2 aria-hidden="true" className="h-4 w-4" />
                Delete account
              </button>
            </div>
          </aside>
        </div>
      </div>

      {editing && (
        <EditDetailsDialog
          section={editing}
          profile={profile}
          roles={roles}
          jobPreferences={jobPreferences}
          skillsCompanies={skillsCompanies}
          onSave={onDetailsChange}
          onClose={() => setEditing(null)}
        />
      )}

      {confirmingDelete && (
        <Dialog
          labelledBy="delete-account-title"
          onClose={closeConfirm}
          className="max-w-[420px] p-6"
        >
          <h2 id="delete-account-title" className="text-[17px] font-extrabold text-[#111318]">
            Delete your account?
          </h2>
          <p className="mt-2 text-[13.5px] leading-relaxed text-[#5C6375]">
            Your account, profile, preferences, saved jobs and alert history will be deleted, and
            you will be signed out. A paid plan ends now, without a refund for the current month.
            This cannot be undone.
          </p>
          <div className="mt-5 flex justify-end gap-2">
            <button
              type="button"
              onClick={closeConfirm}
              className="h-9 cursor-pointer rounded-lg px-4 text-[13px] font-semibold text-[#555C6E] hover:bg-[#F3F4F8]"
            >
              Cancel
            </button>
            <button
              type="button"
              onClick={handleDelete}
              disabled={isDeleting}
              className="h-9 cursor-pointer rounded-lg bg-[#DC2626] px-4 text-[13px] font-semibold text-white hover:bg-[#B91C1C] disabled:opacity-60"
            >
              Delete account
            </button>
          </div>
        </Dialog>
      )}
    </div>
  );
}
