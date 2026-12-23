import React, { useEffect, useState } from 'react';
import { Loader2 } from 'lucide-react';
import {
  getUser,
  getUsers,
  resendEmail,
  updateUser,
  type AdminUser,
  type AdminUserDetails,
  type Page,
  type PlanCode,
  type UserChange,
  type UserQuery,
  type UserStatus,
} from '../api/admin';
import { errorMessage } from '../api/client';
import { OTP } from '../api/otp';
import { getAdminStyles, type Theme } from '../lib/theme';
import { formatTimeAgo } from '../lib/timeAgo';
import { FilterChips, Pagination, SearchBox, SidePanel } from './AdminControls';
import { AdminUsersDownload } from './AdminUsersDownload';
import { useOtpGate } from './useOtpGate';
import { UserAvatar } from './UserAvatar';

/** What the confirmation dialog says each protected change is. Keep in step with the purposes the API requires. */
const OTP_TITLES = {
  [OTP.adminGrant]: 'Make this user an admin',
  [OTP.adminRemove]: 'Remove admin access',
  [OTP.userDisable]: 'Disable this user',
} as const;

/** The purpose a change needs a code for, or null. Enabling and plan changes need none. */
function otpPurposeOf(change: UserChange): keyof typeof OTP_TITLES | null {
  if (change.isAdmin === true) return OTP.adminGrant;
  if (change.isAdmin === false) return OTP.adminRemove;
  if (change.isActive === false) return OTP.userDisable;
  return null;
}

const FILTERS = [
  'All',
  'Free',
  'Pro',
  'Premium',
  'Onboarding',
  'Unsubscribed',
  'Disabled',
  'Admins',
  'Failed email',
] as const;
export type UserFilter = (typeof FILTERS)[number];

interface AdminUsersTabProps {
  theme: Theme;
  initialFilter: UserFilter;
  /** The signed-in admin: the buttons that would lock them out are switched off on their own row. */
  currentUserId?: string;
  onNotify: (message: string) => void;
}

const PAGE_SIZE = 10;
// Waits this long after the last key press before searching.
const SEARCH_DELAY_MS = 300;

const PLAN_NAMES: Record<PlanCode, string> = { free: 'Free', pro: 'Pro', premium: 'Premium' };

const STATUS: Record<UserStatus, { label: string; color: string }> = {
  active: { label: 'Active', color: 'bg-[#22C55E]' },
  onboarding: { label: 'Onboarding', color: 'bg-[#3B82F6]' },
  unsubscribed: { label: 'Unsubscribed', color: 'bg-[#F59E0B]' },
  disabled: { label: 'Disabled', color: 'bg-[#EF4444]' },
};

/** The query for the API. The filters are chips, so only one applies at a time. */
function toQuery(filter: UserFilter, search: string, page: number): UserQuery {
  const query: UserQuery = { search: search.trim(), page, pageSize: PAGE_SIZE };
  if (filter === 'Free' || filter === 'Pro' || filter === 'Premium')
    query.plan = filter.toLowerCase() as PlanCode;
  else if (filter === 'Onboarding' || filter === 'Unsubscribed' || filter === 'Disabled')
    query.status = filter.toLowerCase() as UserStatus;
  else if (filter === 'Admins') query.admin = true;
  else if (filter === 'Failed email') query.failedEmail = true;
  return query;
}

const displayName = (user: AdminUser) => user.fullName?.trim() || user.email;

/** Everyone who signed up, with their plan, preferences and recent emails. Lists come from the API a page at a time. */
export function AdminUsersTab({ theme, initialFilter, currentUserId, onNotify }: AdminUsersTabProps) {
  const { panel, mutedText, divider, divide } = getAdminStyles(theme);
  const [search, setSearch] = useState('');
  const [query, setQuery] = useState({ search: '', filter: initialFilter, page: 1 });
  const [result, setResult] = useState<Page<AdminUser> | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);

  useEffect(() => {
    const timer = setTimeout(
      () => setQuery((prev) => (prev.search === search ? prev : { ...prev, search, page: 1 })),
      SEARCH_DELAY_MS
    );
    return () => clearTimeout(timer);
  }, [search]);

  useEffect(() => {
    let ignore = false;
    getUsers(toQuery(query.filter, query.search, query.page)).then(
      (loaded) => {
        if (ignore) return;
        setResult(loaded);
        setError(null);
      },
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, [query]);

  /** Puts the changed user in place of the old row, so the page does not jump. */
  const replace = (user: AdminUser) =>
    setResult(
      (prev) =>
        prev && { ...prev, items: prev.items.map((row) => (row.id === user.id ? user : row)) }
    );

  const rows = result?.items ?? [];

  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">Users</h1>
        <AdminUsersDownload theme={theme} onNotify={onNotify} />
      </div>

      <div className="flex flex-wrap items-center gap-2">
        <SearchBox
          theme={theme}
          label="Search by name or email"
          value={search}
          onChange={setSearch}
        />
        <FilterChips
          theme={theme}
          label="Filter users"
          options={FILTERS}
          value={query.filter}
          onChange={(filter) => setQuery((prev) => ({ ...prev, filter, page: 1 }))}
        />
      </div>

      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}

      <div className={`grid grid-cols-1 gap-4 ${selectedId ? 'xl:grid-cols-[1fr_360px]' : ''}`}>
        <section
          aria-label="Users"
          aria-busy={!result}
          className={`min-w-0 self-start overflow-hidden rounded-[14px] border ${panel}`}
        >
          {/* `relative` keeps the hidden column heading inside the scroll area. */}
          <div className="relative overflow-x-auto">
            <table className="w-full text-left text-[13px] whitespace-nowrap">
              <thead>
                <tr className={`border-b text-[11px] uppercase ${mutedText} ${divider}`}>
                  <th className="px-4 py-3">User</th>
                  <th className="px-3 py-3">Plan</th>
                  <th className="px-3 py-3">Status</th>
                  <th className="px-3 py-3">Role</th>
                  <th className="px-3 py-3">Joined</th>
                  <th className="px-3 py-3">Last sign-in</th>
                </tr>
              </thead>
              <tbody className={`divide-y ${divide}`}>
                {rows.map((user) => (
                  <tr
                    key={user.id}
                    // The whole row can be clicked. Keyboard users reach it through the name
                    // button, whose click arrives here too.
                    onClick={() => setSelectedId(user.id)}
                    className={`cursor-pointer transition-colors ${
                      selectedId === user.id ? 'bg-[#2563EB]/15' : 'hover:bg-[#7C5CFF]/10'
                    }`}
                  >
                    <td className="px-4 py-3">
                      <div className="flex items-center gap-2.5">
                        <UserAvatar
                          name={displayName(user)}
                          photoDataUrl={null}
                          className="h-8 w-8 text-[11px]"
                        />
                        <div>
                          <button
                            type="button"
                            className="cursor-pointer rounded font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF]"
                          >
                            {displayName(user)}
                          </button>
                          <p className={`text-[11.5px] ${mutedText}`}>{user.email}</p>
                        </div>
                      </div>
                    </td>
                    <td className="px-3 py-3">{PLAN_NAMES[user.plan]}</td>
                    <td className="px-3 py-3">
                      <span className="inline-flex items-center gap-1.5">
                        <span
                          aria-hidden="true"
                          className={`h-2 w-2 rounded-full ${STATUS[user.status].color}`}
                        />
                        {STATUS[user.status].label}
                        {user.isAdmin && ' · Admin'}
                        {user.failedEmails > 0 && (
                          <span className="text-[#F87171]"> · {user.failedEmails} failed</span>
                        )}
                      </span>
                    </td>
                    <td className="px-3 py-3">{user.primaryRole ?? '—'}</td>
                    <td className={`px-3 py-3 ${mutedText}`}>{formatTimeAgo(user.createdAt)}</td>
                    <td className={`px-3 py-3 ${mutedText}`}>
                      {user.lastLoginAt ? formatTimeAgo(user.lastLoginAt) : 'Never'}
                    </td>
                  </tr>
                ))}
                {result && rows.length === 0 && (
                  <tr>
                    <td colSpan={6} className={`px-4 py-10 text-center ${mutedText}`}>
                      No users match.
                    </td>
                  </tr>
                )}
                {!result && !error && (
                  <tr>
                    <td colSpan={6} className="px-4 py-10">
                      <Loader2
                        role="status"
                        aria-label="Loading users"
                        className="mx-auto h-5 w-5 animate-spin text-[#8B6BFF]"
                      />
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
          <Pagination
            theme={theme}
            noun="users"
            page={query.page}
            pageSize={PAGE_SIZE}
            total={result?.total ?? 0}
            onChange={(page) => setQuery((prev) => ({ ...prev, page }))}
          />
        </section>

        {selectedId && (
          <UserPanel
            key={selectedId}
            theme={theme}
            id={selectedId}
            isSelf={selectedId === currentUserId}
            onClose={() => setSelectedId(null)}
            onChanged={(details, message) => {
              replace(details.user);
              onNotify(message);
            }}
          />
        )}
      </div>
    </>
  );
}

interface UserPanelProps {
  theme: Theme;
  id: string;
  /** The panel shows the signed-in admin. The API refuses to remove their admin access or disable them. */
  isSelf: boolean;
  onClose: () => void;
  onChanged: (details: AdminUserDetails, message: string) => void;
}

/** "07:30:00" as "7:30 AM". */
function formatTime(time: string): string {
  const [hours, minutes] = time.split(':').map(Number);
  const suffix = hours < 12 ? 'AM' : 'PM';
  return `${((hours + 11) % 12) + 1}:${String(minutes).padStart(2, '0')} ${suffix}`;
}

/** One user's details, loaded when the panel opens, with the plan, admin and disable controls. */
function UserPanel({ theme, id, isSelf, onClose, onChanged }: UserPanelProps) {
  const { mutedText, input, button } = getAdminStyles(theme);
  const [details, setDetails] = useState<AdminUserDetails | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [confirmingDisable, setConfirmingDisable] = useState(false);
  const otp = useOtpGate();

  useEffect(() => {
    let ignore = false;
    getUser(id).then(
      (loaded) => !ignore && setDetails(loaded),
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, [id]);

  /** A fresh email for the slot of a failed one, prepared by the workers within a few minutes. */
  const sendAgain = async (emailId: number) => {
    setBusy(true);
    setError(null);
    try {
      const { message } = await resendEmail(emailId);
      const loaded = await getUser(id); // a failed email of today is replaced, so the list changes
      setDetails(loaded);
      onChanged(loaded, message);
    } catch (reason) {
      setError(errorMessage(reason));
    }
    setBusy(false);
  };

  const change = async (values: UserChange, message: string) => {
    setBusy(true);
    setError(null);
    // The risky changes need a code from the admin's email first. Each has its own flag; the API checks it again.
    const purpose = otpPurposeOf(values);
    try {
      const unlocked = !purpose || (await otp.require(purpose, OTP_TITLES[purpose]));
      if (unlocked) {
        const saved = await updateUser(id, values);
        setDetails(saved);
        onChanged(saved, message);
      }
    } catch (reason) {
      setError(errorMessage(reason));
    }
    setBusy(false);
    setConfirmingDisable(false);
  };

  const errorText = error && (
    <p role="alert" className="mt-3 text-[12px] font-medium break-words text-[#F87171]">
      {error}
    </p>
  );

  if (!details) {
    return (
      <SidePanel theme={theme} title="User" onClose={onClose}>
        {errorText ?? (
          <Loader2
            role="status"
            aria-label="Loading the user"
            className="mx-auto my-6 h-5 w-5 animate-spin text-[#8B6BFF]"
          />
        )}
      </SidePanel>
    );
  }

  const { user } = details;
  const name = displayName(user);
  const action = `h-8 cursor-pointer rounded-[8px] border px-3 text-[12px] font-semibold transition-colors disabled:cursor-not-allowed disabled:opacity-60 ${button}`;
  const slots = details.slots.map(
    (slot) => `${formatTime(slot.localTime)}${slot.isEnabled ? '' : ' (off)'}`
  );

  return (
    <SidePanel theme={theme} title={name} onClose={onClose}>
      <p className={`text-[12px] break-all ${mutedText}`}>{user.email}</p>
      <p className="mt-1 text-[12px] font-semibold">
        {STATUS[user.status].label}
        {user.isAdmin && ' · Admin'}
        {!user.alertsEnabled && ' · Alerts paused'}
      </p>
      {!user.usesGoogle && (
        <p className={`mt-0.5 text-[12px] ${mutedText}`}>
          Made with a password, which no longer exists. Gets in by signing in with Google under this
          email.
        </p>
      )}

      <label className="mt-4 block text-[12.5px] font-bold">
        Plan
        <select
          value={user.plan}
          disabled={busy}
          onChange={(e) =>
            void change(
              { plan: e.target.value as PlanCode },
              `${name} is on ${PLAN_NAMES[e.target.value as PlanCode]} now.`
            )
          }
          className={`mt-1.5 h-9 w-full cursor-pointer rounded-[9px] border px-3 text-[13px] font-normal focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${input}`}
        >
          {Object.entries(PLAN_NAMES).map(([plan, planName]) => (
            <option key={plan} value={plan}>
              {planName}
            </option>
          ))}
        </select>
        <span className={`mt-1 block text-[11.5px] font-normal ${mutedText}`}>
          This gives the plan without a payment (Razorpay is not involved). A smaller plan switches off
          the later alert times.
        </span>
      </label>

      <h3 className="mt-4 text-[12.5px] font-bold">Preferences</h3>
      <dl className="mt-2 grid grid-cols-[100px_1fr] gap-y-2 text-[12px]">
        <Detail label="Roles" className={mutedText} values={details.roles} />
        <Detail label="Work mode" className={mutedText} values={details.workModes} />
        <Detail label="Locations" className={mutedText} values={details.locations} />
        <Detail label="Company types" className={mutedText} values={details.companyTypes} />
        <Detail label="Skills" className={mutedText} values={details.skills} />
        <Detail
          label="Experience"
          className={mutedText}
          values={details.experience ? [details.experience] : []}
        />
        <Detail label="City" className={mutedText} values={details.city ? [details.city] : []} />
        <Detail label="Alert times" className={mutedText} values={slots} />
        <Detail label="Saved jobs" className={mutedText} values={[String(details.savedJobs)]} />
      </dl>

      <h3 className="mt-4 text-[12.5px] font-bold">Recent emails</h3>
      {details.recentEmails.length === 0 ? (
        <p className={`mt-1.5 text-[12px] ${mutedText}`}>No emails yet.</p>
      ) : (
        <ul className="mt-2 space-y-1.5 text-[12px]">
          {details.recentEmails.map((email) => {
            const ok = email.status === 'sent';
            const failed =
              email.status === 'failed' ||
              email.status === 'bounced' ||
              email.status === 'complained';
            return (
              <li key={email.id} title={email.error ?? undefined}>
                <span className="flex justify-between gap-2">
                  <span>
                    {new Date(email.queuedAt).toLocaleDateString('en-IN', {
                      day: 'numeric',
                      month: 'short',
                    })}
                    , {email.slot.replace('_', '-')} · {email.jobCount} jobs
                  </span>
                  <span
                    className={`font-bold capitalize ${
                      ok
                        ? theme === 'light'
                          ? 'text-[#15803D]'
                          : 'text-[#4ADE80]'
                        : failed
                          ? theme === 'light'
                            ? 'text-[#DC2626]'
                            : 'text-[#F87171]'
                          : ''
                    }`}
                  >
                    {email.status}
                  </span>
                </span>
                {failed && email.error && (
                  <span className={`block break-words ${mutedText}`}>{email.error}</span>
                )}
                {email.status === 'failed' && (
                  <button
                    type="button"
                    disabled={busy}
                    aria-label={`Send the ${email.slot.replace('_', '-')} email again`}
                    onClick={() => void sendAgain(email.id)}
                    className={`mt-1 h-7 cursor-pointer rounded-[7px] border px-2.5 text-[12px] font-semibold disabled:cursor-default disabled:opacity-60 ${button}`}
                  >
                    Send again
                  </button>
                )}
              </li>
            );
          })}
        </ul>
      )}

      {errorText}
      {otp.dialog}

      {confirmingDisable && (
        <p role="status" className={`mt-4 text-[12px] ${mutedText}`}>
          {name} will be signed out at once, cannot sign in, and gets no more emails until enabled
          again. A paid plan stops renewing within an hour; nothing is refunded.
        </p>
      )}
      {isSelf && (
        <p className={`mt-4 text-[12px] ${mutedText}`}>
          This is your own account. You cannot remove your own admin access or disable yourself; ask another admin.
        </p>
      )}
      <div className="mt-4 flex flex-wrap gap-2">
        <button
          type="button"
          disabled={busy || (isSelf && user.isAdmin)}
          onClick={() =>
            void change(
              { isAdmin: !user.isAdmin },
              user.isAdmin ? `${name} is no longer an admin.` : `${name} is an admin now.`
            )
          }
          className={action}
        >
          {user.isAdmin ? 'Remove admin' : 'Make admin'}
        </button>
        {user.status === 'disabled' ? (
          <button
            type="button"
            disabled={busy}
            onClick={() => void change({ isActive: true }, `${name} is enabled.`)}
            className={action}
          >
            Enable user
          </button>
        ) : (
          <button
            type="button"
            disabled={busy || isSelf}
            onClick={() =>
              confirmingDisable
                ? void change({ isActive: false }, `${name} is disabled.`)
                : setConfirmingDisable(true)
            }
            className={action}
          >
            {confirmingDisable ? 'Disable for sure' : 'Disable user'}
          </button>
        )}
      </div>
    </SidePanel>
  );
}

interface DetailProps {
  label: string;
  /** Classes for the label. */
  className: string;
  values: string[];
}

/** One row of the details list. An empty preference means "no filter". */
function Detail({ label, className, values }: DetailProps): React.ReactNode {
  return (
    <>
      <dt className={className}>{label}</dt>
      <dd className="font-medium break-words">{values.join(', ') || 'Not set'}</dd>
    </>
  );
}
