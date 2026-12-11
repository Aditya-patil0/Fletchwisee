import React, { useState } from 'react';
import {
  getUserStatus,
  hasFailedEmail,
  PLANS,
  type AdminEmail,
  type AdminPlan,
  type AdminUser,
  type UserStatus,
} from '../data/adminData';
import { getPageRange } from '../lib/pagination';
import { getAdminStyles, type Theme } from '../lib/theme';
import { FilterChips, Pagination, SearchBox, SidePanel } from './AdminControls';
import { UserAvatar } from './UserAvatar';

const FILTERS = [
  'All',
  'Free',
  'Pro',
  'Premium',
  'Onboarding',
  'Unsubscribed',
  'Disabled',
  'Failed email',
] as const;
export type UserFilter = (typeof FILTERS)[number];

/** The parts of a user an admin can change. */
export type UserChanges = Partial<Pick<AdminUser, 'plan' | 'isAdmin' | 'isActive'>>;

interface AdminUsersTabProps {
  theme: Theme;
  users: AdminUser[];
  initialFilter: UserFilter;
  onChange: (id: number, changes: UserChanges) => void;
}

const PAGE_SIZE = 5;

const PLAN_NAMES: Record<AdminPlan, string> = { free: 'Free', pro: 'Pro', premium: 'Premium' };

const STATUS_COLORS: Record<UserStatus, string> = {
  Active: 'bg-[#22C55E]',
  Onboarding: 'bg-[#3B82F6]',
  Unsubscribed: 'bg-[#F59E0B]',
  Disabled: 'bg-[#EF4444]',
};

function matchesFilter(user: AdminUser, filter: UserFilter): boolean {
  switch (filter) {
    case 'All':
      return true;
    case 'Free':
    case 'Pro':
    case 'Premium':
      return PLAN_NAMES[user.plan] === filter;
    case 'Failed email':
      return hasFailedEmail(user);
    default:
      return getUserStatus(user) === filter;
  }
}

/** Alert times in use: a lower plan keeps the first ones the user chose. */
function getAlertTimes(user: AdminUser): string {
  const limit = PLANS.find((plan) => plan.code === user.plan)?.maxAlertTimes;
  return user.alertTimes.slice(0, limit).join(', ') || 'None';
}

function formatEmail({ daysAgo, slot, jobCount }: AdminEmail): string {
  const day = daysAgo === 0 ? 'Today' : daysAgo === 1 ? 'Yesterday' : `${daysAgo} days ago`;
  return `${day}, ${slot.toLowerCase()} · ${jobCount} jobs`;
}

/** Everyone who signed up, with their plan, preferences and recent emails. */
export function AdminUsersTab({ theme, users, initialFilter, onChange }: AdminUsersTabProps) {
  const { panel, mutedText, divider, divide } = getAdminStyles(theme);
  const [search, setSearch] = useState('');
  const [filter, setFilter] = useState<UserFilter>(initialFilter);
  const [page, setPage] = useState(1);
  const [selectedId, setSelectedId] = useState<number | null>(null);

  const query = search.trim().toLowerCase();
  const matches = users.filter(
    (user) =>
      matchesFilter(user, filter) && `${user.name} ${user.email}`.toLowerCase().includes(query)
  );
  const { start } = getPageRange(page, PAGE_SIZE, matches.length);
  const selected = users.find((user) => user.id === selectedId);

  return (
    <>
      <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">Users</h1>

      <div className="flex flex-wrap items-center gap-2">
        <SearchBox
          theme={theme}
          label="Search by name or email"
          value={search}
          onChange={(value) => {
            setSearch(value);
            setPage(1);
          }}
        />
        <FilterChips
          theme={theme}
          label="Filter users"
          options={FILTERS}
          value={filter}
          onChange={(value) => {
            setFilter(value);
            setPage(1);
          }}
        />
      </div>

      <div className={`grid grid-cols-1 gap-4 ${selected ? 'xl:grid-cols-[1fr_340px]' : ''}`}>
        <section
          aria-label="Users"
          className={`min-w-0 self-start overflow-hidden rounded-[14px] border ${panel}`}
        >
          <div className="overflow-x-auto">
            <table className="w-full text-left text-[13px] whitespace-nowrap">
              <thead>
                <tr className={`border-b text-[11px] uppercase ${mutedText} ${divider}`}>
                  <th className="px-4 py-3">User</th>
                  <th className="px-3 py-3">Plan</th>
                  <th className="px-3 py-3">Status</th>
                  <th className="px-3 py-3">Role</th>
                  <th className="px-3 py-3">Alert times</th>
                  <th className="px-3 py-3">Last login</th>
                </tr>
              </thead>
              <tbody className={`divide-y ${divide}`}>
                {matches.slice(start, start + PAGE_SIZE).map((user) => {
                  const status = getUserStatus(user);
                  return (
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
                            name={user.name}
                            photoDataUrl={null}
                            className="h-8 w-8 text-[11px]"
                          />
                          <div>
                            <button
                              type="button"
                              className="cursor-pointer rounded font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF]"
                            >
                              {user.name}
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
                            className={`h-2 w-2 rounded-full ${STATUS_COLORS[status]}`}
                          />
                          {status}
                        </span>
                      </td>
                      <td className="px-3 py-3">{user.roles[0] ?? '—'}</td>
                      <td className="px-3 py-3 tabular-nums">{getAlertTimes(user)}</td>
                      <td className={`px-3 py-3 ${mutedText}`}>{user.lastLogin}</td>
                    </tr>
                  );
                })}
                {matches.length === 0 && (
                  <tr>
                    <td colSpan={6} className={`px-4 py-10 text-center ${mutedText}`}>
                      No users match.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
          <Pagination
            theme={theme}
            noun="users"
            page={page}
            pageSize={PAGE_SIZE}
            total={matches.length}
            onChange={setPage}
          />
        </section>

        {selected && (
          <UserPanel
            key={selected.id}
            theme={theme}
            user={selected}
            onClose={() => setSelectedId(null)}
            onChange={(changes) => onChange(selected.id, changes)}
          />
        )}
      </div>
    </>
  );
}

interface UserPanelProps {
  theme: Theme;
  user: AdminUser;
  onClose: () => void;
  onChange: (changes: UserChanges) => void;
}

function UserPanel({ theme, user, onClose, onChange }: UserPanelProps) {
  const { mutedText, input, button } = getAdminStyles(theme);
  const action = `h-8 cursor-pointer rounded-[8px] border px-3 text-[12px] font-semibold transition-colors ${button}`;
  return (
    <SidePanel theme={theme} title={user.name} onClose={onClose}>
      <p className={`text-[12px] break-all ${mutedText}`}>{user.email}</p>
      <p className="mt-1 text-[12px] font-semibold">
        {getUserStatus(user)}
        {user.isAdmin && ' · Admin'}
      </p>

      <label className="mt-4 block text-[12.5px] font-bold">
        Plan
        <select
          value={user.plan}
          onChange={(e) => onChange({ plan: e.target.value as AdminPlan })}
          className={`mt-1.5 h-9 w-full cursor-pointer rounded-[9px] border px-3 text-[13px] font-normal focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${input}`}
        >
          {Object.entries(PLAN_NAMES).map(([plan, name]) => (
            <option key={plan} value={plan}>
              {name}
            </option>
          ))}
        </select>
      </label>

      <h3 className="mt-4 text-[12.5px] font-bold">Preferences</h3>
      <dl className="mt-2 grid grid-cols-[100px_1fr] gap-y-2 text-[12px]">
        <Detail label="Roles" className={mutedText} values={user.roles} />
        <Detail label="Work mode" className={mutedText} values={user.workModes} />
        <Detail label="Locations" className={mutedText} values={user.locations} />
        <Detail label="Skills" className={mutedText} values={user.skills} />
        <Detail label="Company types" className={mutedText} values={user.companyTypes} />
        <dt className={mutedText}>Alert times</dt>
        <dd className="font-medium">{getAlertTimes(user)}</dd>
      </dl>

      <h3 className="mt-4 text-[12.5px] font-bold">Recent emails</h3>
      {user.emails.length === 0 ? (
        <p className={`mt-1.5 text-[12px] ${mutedText}`}>No emails yet.</p>
      ) : (
        <ul className="mt-2 space-y-1.5 text-[12px]">
          {user.emails.map((email) => (
            <li key={email.id} className="flex justify-between gap-2">
              <span>{formatEmail(email)}</span>
              <span
                className={`font-bold ${
                  email.status === 'Sent'
                    ? theme === 'light'
                      ? 'text-[#15803D]'
                      : 'text-[#4ADE80]'
                    : theme === 'light'
                      ? 'text-[#DC2626]'
                      : 'text-[#F87171]'
                }`}
              >
                {email.status}
              </span>
            </li>
          ))}
        </ul>
      )}

      <div className="mt-5 flex flex-wrap gap-2">
        <button type="button" onClick={() => onChange({ isAdmin: !user.isAdmin })} className={action}>
          {user.isAdmin ? 'Remove admin' : 'Make admin'}
        </button>
        <button
          type="button"
          onClick={() => onChange({ isActive: !user.isActive })}
          className={action}
        >
          {user.isActive ? 'Disable user' : 'Enable user'}
        </button>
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
      <dd className="font-medium">{values.join(', ') || 'Not set'}</dd>
    </>
  );
}
