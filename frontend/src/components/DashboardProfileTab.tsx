import React, { useCallback, useState } from 'react';
import {
  Bell,
  Briefcase,
  Building2,
  ChevronRight,
  Code2,
  CreditCard,
  Download,
  Factory,
  FileText,
  GraduationCap,
  MapPin,
  KeyRound,
  Smartphone,
  Trash2,
} from 'lucide-react';
import { changePassword, sendPasswordLink, type CurrentUser } from '../api/auth';
import { COUNTRY_DIAL_CODES } from '../data/locations';
import { COMPANY_TYPES } from '../data/skillsAndCompanies';
import { downloadJson } from '../lib/download';
import { isResumeEnabled } from '../lib/features';
import { getDashboardStyles, type Theme } from '../lib/theme';
import type { PlanId } from './ChoosePlanStep';
import type { DashboardTab } from './DashboardSidebar';
import { Dialog } from './Dialog';
import {
  EditDetailsDialog,
  type DetailsChanges,
  type EditableSection,
} from './EditDetailsDialog';
import type { JobPreferencesData } from './JobPreferencesStep';
import { NewPasswordForm } from './NewPasswordForm';
import type { UserProfileData } from './PersonalDetailsCard';
import type { SkillsCompaniesData } from './SkillsCompaniesStep';
import { UserAvatar } from './UserAvatar';

interface DashboardProfileTabProps {
  theme: Theme;
  /** Null for the sample user, who has no account and so no password. */
  account: CurrentUser | null;
  onPasswordChange: (account: CurrentUser) => void;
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

/**
 * Emails a link to set a first password. Being signed in is not enough for that: whoever gets hold of an open
 * session could otherwise add a password and keep it.
 */
function FirstPasswordRequest({ email, onClose }: { email: string; onClose: () => void }) {
  const [state, setState] = useState<'ready' | 'sending' | 'sent'>('ready');
  const [error, setError] = useState<string | null>(null);

  const handleSend = async () => {
    setError(null);
    setState('sending');
    try {
      await sendPasswordLink(email);
      setState('sent');
    } catch (reason) {
      setError((reason as Error).message);
      setState('ready');
    }
  };

  return (
    <>
      <p role="status" className="text-[13.5px] leading-relaxed break-words text-[#5C6375]">
        {state === 'sent'
          ? `A link is on its way to ${email}. It works once, for one hour. Also look in your spam folder.`
          : `We will email a link to ${email}, where you choose your password. Then you can also sign in without Google.`}
      </p>
      {error && (
        <p role="alert" className="mt-3 text-[13px] font-medium text-[#DC2626]">
          {error}
        </p>
      )}
      <div className="mt-5 flex justify-end gap-2">
        <button
          type="button"
          onClick={onClose}
          className="h-9 cursor-pointer rounded-lg px-4 text-[13px] font-semibold text-[#555C6E] hover:bg-[#F3F4F8]"
        >
          {state === 'sent' ? 'Close' : 'Cancel'}
        </button>
        {state !== 'sent' && (
          <button
            type="button"
            disabled={state === 'sending'}
            onClick={handleSend}
            className="h-9 cursor-pointer rounded-lg bg-[#2563EB] px-4 text-[13px] font-semibold text-white hover:bg-[#1D4ED8] disabled:cursor-default disabled:opacity-70"
          >
            Email me a link
          </button>
        )}
      </div>
    </>
  );
}

interface ProfileCard {
  title: string;
  summary: string;
  icon: React.ComponentType<{ className?: string }>;
  onOpen: () => void;
}

const PLAN_NAMES: Record<PlanId, string> = { free: 'Free', pro: 'Pro', premium: 'Premium' };

/** Cities are saved as "Pune, Maharashtra"; the cards show only the first part. */
const shortCity = (city: string) => city.split(',')[0].trim();

/** Profile tab: review and edit the onboarding answers, download them, or delete the account. */
export function DashboardProfileTab({
  theme,
  account,
  onPasswordChange,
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
  const [changingPassword, setChangingPassword] = useState(false);
  const closePassword = useCallback(() => setChangingPassword(false), []);
  const closeConfirm = useCallback(() => setConfirmingDelete(false), []);

  const dialCode = COUNTRY_DIAL_CODES.find((c) => c.iso === profile.countryIso)?.dial ?? '';
  const companyTypes = skillsCompanies.companyTypes.map(
    (id) => COMPANY_TYPES.find((type) => type.id === id)?.label ?? id
  );

  const cards: ProfileCard[] = [
    {
      title: 'Personal details',
      summary: [`${dialCode} ${profile.phoneNumber}`.trim(), shortCity(profile.city)].join(' · '),
      icon: Smartphone,
      onOpen: () => setEditing('personal'),
    },
    {
      title: 'Roles',
      summary: [jobPreferences.primaryRole, jobPreferences.secondaryRole]
        .filter(Boolean)
        .join(', '),
      icon: Briefcase,
      onOpen: () => setEditing('preferences'),
    },
    {
      title: 'Work mode and locations',
      summary: [...jobPreferences.workModes, ...jobPreferences.preferredLocations.map(shortCity)]
        .join(', '),
      icon: MapPin,
      onOpen: () => setEditing('preferences'),
    },
    {
      title: 'Skills and experience',
      summary: `${skillsCompanies.experience} · ${skillsCompanies.skills.join(', ')}`,
      icon: Code2,
      onOpen: () => setEditing('skills'),
    },
    {
      title: 'Company types',
      summary: companyTypes.join(', '),
      icon: Factory,
      onOpen: () => setEditing('skills'),
    },
    {
      title: 'Dream companies',
      summary: skillsCompanies.dreamCompanies.join(', ') || 'None added',
      icon: Building2,
      onOpen: () => setEditing('skills'),
    },
    {
      title: 'Highest qualification',
      summary: skillsCompanies.qualification,
      icon: GraduationCap,
      onOpen: () => setEditing('skills'),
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
    {
      title: 'Alerts',
      summary: alertsEnabled ? 'On' : 'Paused',
      icon: Bell,
      onOpen: () => onSelectTab('alerts'),
    },
    {
      title: 'Plan',
      summary: PLAN_NAMES[plan],
      icon: CreditCard,
      onOpen: () => onSelectTab('plan'),
    },
    ...(account
      ? [
          {
            title: 'Password',
            summary: account.hasPassword
              ? ['Set', account.username].filter(Boolean).join(' · ')
              : 'Not set. You sign in with Google',
            icon: KeyRound,
            onOpen: () => setChangingPassword(true),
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
    downloadJson('fletchwise-data.json', {
      exportedAt: new Date().toISOString(),
      profile,
      jobPreferences,
      skillsCompanies,
      plan,
      alertsEnabled,
    });

  return (
    <div className="mx-auto flex w-full max-w-[1060px] flex-col gap-4">
      <section
        className={`flex items-center gap-3.5 rounded-[16px] border px-5 py-4 backdrop-blur-sm ${panel}`}
      >
        <UserAvatar
          name={profile.fullName}
          photoDataUrl={profile.photoDataUrl}
          className="h-[54px] w-[54px] text-[18px]"
        />
        <div className="min-w-0">
          <h1 className="truncate text-[20px] font-extrabold tracking-[-0.02em]">
            {profile.fullName}
          </h1>
          <p className={`mt-0.5 truncate text-[13px] ${mutedText}`}>{profile.email}</p>
        </div>
      </section>

      <div className="grid grid-cols-1 gap-3 md:grid-cols-2">
        {cards.map(({ title, summary, icon: Icon, onOpen }) => (
          <button
            key={title}
            type="button"
            onClick={onOpen}
            className={`group flex min-w-0 cursor-pointer items-center gap-3 rounded-[14px] border px-4 py-3.5 text-left backdrop-blur-sm transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] ${panel} ${
              isLight ? 'hover:border-[#B9AFF4]' : 'hover:border-[#7C5CFF]/45'
            }`}
          >
            <span
              className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-[10px] ${
                isLight ? 'bg-[#F0ECFE] text-[#5B45F5]' : 'bg-white/[0.06] text-[#B8AFD1]'
              }`}
            >
              <Icon className="h-[17px] w-[17px]" />
            </span>
            <span className="min-w-0 flex-1">
              <span className="block text-[13.5px] font-bold">{title}</span>
              <span className={`mt-0.5 block truncate text-[12px] ${mutedText}`}>{summary}</span>
            </span>
            <ChevronRight
              aria-hidden="true"
              className={`h-4 w-4 shrink-0 transition-transform group-hover:translate-x-0.5 ${mutedText}`}
            />
          </button>
        ))}
      </div>

      <div
        className={`flex flex-wrap items-center justify-between gap-3 border-t pt-3.5 ${
          isLight ? 'border-[#DFDAFA]' : 'border-white/[0.08]'
        }`}
      >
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

      {account && changingPassword && (
        <Dialog
          labelledBy="password-title"
          onClose={closePassword}
          dismissible={false}
          className="max-w-[420px] p-6"
        >
          <h2 id="password-title" className="mb-4 text-[17px] font-extrabold text-[#111318]">
            {account.hasPassword ? 'Change your password' : 'Set a password'}
          </h2>
          {account.hasPassword ? (
            <NewPasswordForm
              askUsername={!account.username}
              askCurrentPassword
              submitLabel="Save password"
              onSubmit={async ({ password, currentPassword, username }) => {
                onPasswordChange(
                  await changePassword({ newPassword: password, currentPassword, username })
                );
                closePassword();
              }}
              cancelLabel="Cancel"
              onCancel={closePassword}
            />
          ) : (
            <FirstPasswordRequest email={account.email} onClose={closePassword} />
          )}
        </Dialog>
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
            you will be signed out. This cannot be undone.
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
