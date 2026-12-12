import { useState } from 'react';
import {
  SAMPLE_ACTIVITY,
  SAMPLE_COMPANIES,
  SAMPLE_ROLES,
  SAMPLE_USERS,
  type AdminActivity,
} from '../data/adminData';
import type { Theme } from '../lib/theme';
import { AdminActivityTab } from './AdminActivityTab';
import { AdminInsightsTab } from './AdminInsightsTab';
import { AdminUsersTab, type UserChanges, type UserFilter } from './AdminUsersTab';

export type SampleTab = 'users' | 'insights' | 'activity';

interface AdminSampleTabsProps {
  theme: Theme;
  tab: SampleTab;
  /** Filter to open the users with. */
  userFilter: UserFilter;
  onNotify: (message: string) => void;
}

/**
 * The admin tabs that have no API yet, on made-up data. AdminDashboardView loads this file in local
 * development only, so a production build contains neither these tabs nor the sample people.
 * Changes stay in memory.
 */
export default function AdminSampleTabs({
  theme,
  tab,
  userFilter,
  onNotify,
}: AdminSampleTabsProps) {
  const [users, setUsers] = useState(SAMPLE_USERS);
  const [activity, setActivity] = useState(SAMPLE_ACTIVITY);
  const isLight = theme === 'light';

  const recordChange = (category: AdminActivity['category'], message: string) => {
    setActivity((prev) => [
      {
        id: Math.max(0, ...prev.map((entry) => entry.id)) + 1,
        category,
        message,
        time: 'Just now',
      },
      ...prev,
    ]);
    onNotify(`${message}.`);
  };

  const handleChangeUser = (id: number, changes: UserChanges) => {
    const user = users.find((candidate) => candidate.id === id);
    if (!user) return;
    setUsers(
      users.map((candidate) => (candidate.id === id ? { ...candidate, ...changes } : candidate))
    );
    if (changes.plan) recordChange('Users', `Changed the plan of ${user.name} to ${changes.plan}`);
    if (changes.isAdmin !== undefined)
      recordChange(
        'Users',
        changes.isAdmin ? `Made ${user.name} an admin` : `Removed admin access from ${user.name}`
      );
    if (changes.isActive !== undefined)
      recordChange('Users', `${changes.isActive ? 'Enabled' : 'Disabled'} user ${user.name}`);
  };

  return (
    <>
      <p
        className={`self-start rounded-full border px-3 py-1 text-[11.5px] font-semibold ${
          isLight
            ? 'border-[#F3D08A] bg-[#FEF3C7] text-[#92400E]'
            : 'border-[#FBBF24]/30 bg-[#422E14] text-[#FBBF24]'
        }`}
      >
        Sample data · changes are not saved · local development only
      </p>
      {tab === 'users' && (
        <AdminUsersTab
          // The key resets the tab when it is opened again with another filter.
          key={userFilter}
          theme={theme}
          users={users}
          initialFilter={userFilter}
          onChange={handleChangeUser}
        />
      )}
      {tab === 'insights' && (
        <AdminInsightsTab
          theme={theme}
          companies={SAMPLE_COMPANIES}
          roles={SAMPLE_ROLES}
          onNotify={onNotify}
        />
      )}
      {tab === 'activity' && (
        <AdminActivityTab theme={theme} activity={activity} onNotify={onNotify} />
      )}
    </>
  );
}
