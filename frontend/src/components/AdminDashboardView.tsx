import { useState } from 'react';
import {
  Activity,
  ArrowUpRight,
  CreditCard,
  History,
  LayoutGrid,
  LineChart,
  Moon,
  Sun,
  Users,
} from 'lucide-react';
import {
  SAMPLE_ACTIVITY,
  SAMPLE_COMPANIES,
  SAMPLE_FETCH_RUNS,
  SAMPLE_ROLES,
  SAMPLE_USERS,
  type AdminActivity,
} from '../data/adminData';
import { navigate, usePath } from '../lib/navigation';
import { getAdminStyles, type Theme } from '../lib/theme';
import { AdminActivityTab } from './AdminActivityTab';
import { AdminBillingTab } from './AdminBillingTab';
import { AdminCatalogTab } from './AdminCatalogTab';
import type { CompanyDraft, CompanyFilter } from './AdminCompanies';
import { AdminHealthTab } from './AdminHealthTab';
import { AdminInsightsTab } from './AdminInsightsTab';
import type { RoleDraft } from './AdminRoles';
import { AdminUsersTab, type UserChanges, type UserFilter } from './AdminUsersTab';
import { LeftPanelRings, RightCanvasRings } from './BackgroundRings';
import { FletchwiseLogoIcon } from './Icons';

interface AdminDashboardViewProps {
  theme: Theme;
  onToggleTheme: (next: Theme) => void;
  onExit: () => void;
  onNotify: (message: string) => void;
}

// The open tab, with the filter it starts on.
type OpenTab =
  | { tab: 'health' | 'insights' | 'billing' | 'activity' }
  | { tab: 'catalog'; filter: CompanyFilter }
  | { tab: 'users'; filter: UserFilter };

const HEALTH: OpenTab = { tab: 'health' };

// Every address of the admin dashboard. The last two open a tab with a filter already chosen.
const PAGES: Record<string, OpenTab> = {
  '/admin': HEALTH,
  '/admin/catalog': { tab: 'catalog', filter: 'All' },
  '/admin/users': { tab: 'users', filter: 'All' },
  '/admin/insights': { tab: 'insights' },
  '/admin/billing': { tab: 'billing' },
  '/admin/activity': { tab: 'activity' },
  '/admin/catalog?filter=failing': { tab: 'catalog', filter: 'Failing' },
  '/admin/users?filter=failed-email': { tab: 'users', filter: 'Failed email' },
};

const NAV: { label: string; icon: typeof Activity; path: string }[] = [
  { label: 'Health', icon: Activity, path: '/admin' },
  { label: 'Catalog', icon: LayoutGrid, path: '/admin/catalog' },
  { label: 'Users', icon: Users, path: '/admin/users' },
  { label: 'Insights', icon: LineChart, path: '/admin/insights' },
  { label: 'Plans & billing', icon: CreditCard, path: '/admin/billing' },
  { label: 'Activity log', icon: History, path: '/admin/activity' },
];

/** Id for a new row. The database will assign these. */
function nextId(rows: { id: number }[]): number {
  return Math.max(0, ...rows.map((row) => row.id)) + 1;
}

/**
 * Admin dashboard on sample data. Changes stay in memory until the page is left.
 * It does not check the admin role yet, so App.tsx opens this in local development only.
 */
export default function AdminDashboardView({
  theme,
  onToggleTheme,
  onExit,
  onNotify,
}: AdminDashboardViewProps) {
  const { button, divider } = getAdminStyles(theme);
  const isLight = theme === 'light';
  const open = PAGES[usePath()] ?? HEALTH;
  const [companies, setCompanies] = useState(SAMPLE_COMPANIES);
  const [roles, setRoles] = useState(SAMPLE_ROLES);
  const [users, setUsers] = useState(SAMPLE_USERS);
  const [activity, setActivity] = useState(SAMPLE_ACTIVITY);

  // Every admin change is logged, as the API will do in audit_log.
  const recordChange = (category: AdminActivity['category'], message: string) => {
    setActivity((prev) => [{ id: nextId(prev), category, message, time: 'Just now' }, ...prev]);
    onNotify(`${message}.`);
  };

  const handleSaveCompany = (id: number | null, draft: CompanyDraft) => {
    const existing = companies.find((company) => company.id === id);
    if (!existing) {
      const added = {
        ...draft,
        id: nextId(companies),
        openJobs: 0,
        lastFetch: null,
        consecutiveFailures: 0,
      };
      setCompanies([added, ...companies]);
      recordChange('Catalog', `Added company ${draft.name}`);
      return;
    }
    setCompanies(
      companies.map((company) => (company.id === id ? { ...company, ...draft } : company))
    );
    recordChange(
      'Catalog',
      existing.active === draft.active
        ? `Updated company ${draft.name}`
        : `Set ${draft.name} to ${draft.active ? 'active' : 'inactive'}`
    );
  };

  const handleSaveRole = (id: number | null, draft: RoleDraft) => {
    if (id === null) {
      setRoles([...roles, { ...draft, id: nextId(roles), matchedToday: 0 }]);
      recordChange('Catalog', `Added role ${draft.name}`);
      return;
    }
    setRoles(roles.map((role) => (role.id === id ? { ...role, ...draft } : role)));
    recordChange('Catalog', `Updated role ${draft.name}`);
  };

  const handleChangeUser = (id: number, changes: UserChanges) => {
    const user = users.find((candidate) => candidate.id === id);
    if (!user) return;
    setUsers(users.map((candidate) => (candidate.id === id ? { ...candidate, ...changes } : candidate)));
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
    <div
      className={`flex min-h-screen w-full flex-col lg:h-screen lg:flex-row lg:overflow-hidden ${
        isLight ? 'bg-[#F4F2FC] text-[#141122]' : 'bg-[#140B21] text-white'
      }`}
    >
      {/* A sidebar on desktop, a header on smaller screens. */}
      <aside
        className={`relative flex shrink-0 flex-col gap-3 overflow-hidden border-b px-4 py-3 lg:w-[240px] lg:gap-6 lg:border-r lg:border-b-0 lg:py-5 ${divider} ${
          isLight ? 'fletchwise-left-bg-light' : 'fletchwise-left-bg'
        }`}
      >
        <LeftPanelRings theme={theme} />
        <div className="relative z-10 flex items-center gap-2 lg:px-2">
          <FletchwiseLogoIcon className="h-[26px] w-[26px]" />
          <span className="text-[18px] font-bold tracking-[-0.02em]">Fletchwise</span>
          <span className="rounded-[6px] bg-[#C2410C] px-2 py-0.5 text-[11px] font-bold text-white">
            Admin
          </span>
        </div>

        <nav aria-label="Admin" className="relative z-10 flex gap-1 overflow-x-auto lg:flex-col">
          {NAV.map(({ label, icon: Icon, path }) => {
            const isOpen = PAGES[path].tab === open.tab;
            return (
              <button
                key={label}
                type="button"
                aria-current={isOpen ? 'page' : undefined}
                onClick={() => navigate(path)}
                className={`flex h-9 shrink-0 cursor-pointer items-center gap-2.5 rounded-[10px] px-3 text-[13.5px] font-semibold transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-[#8565FF] ${
                  isOpen ? 'bg-[#2563EB] text-white' : 'hover:bg-[#7C5CFF]/15'
                }`}
              >
                <Icon aria-hidden="true" className="h-4 w-4" />
                {label}
              </button>
            );
          })}
        </nav>

        <div className="relative z-10 flex gap-2 lg:mt-auto lg:flex-col">
          <button
            type="button"
            onClick={() => onToggleTheme(isLight ? 'dark' : 'light')}
            className={`flex h-9 flex-1 cursor-pointer items-center justify-center gap-2 rounded-[9px] border text-[12.5px] font-semibold lg:flex-none ${button}`}
          >
            {isLight ? <Moon className="h-3.5 w-3.5" /> : <Sun className="h-3.5 w-3.5" />}
            {isLight ? 'Dark mode' : 'Light mode'}
          </button>
          <button
            type="button"
            onClick={onExit}
            className={`flex h-9 flex-1 cursor-pointer items-center justify-center gap-2 rounded-[9px] border text-[12.5px] font-semibold lg:flex-none ${button}`}
          >
            User view
            <ArrowUpRight className="h-3.5 w-3.5" />
          </button>
        </div>
      </aside>

      <main
        className={`relative flex-1 lg:overflow-y-auto ${
          isLight ? 'fletchwise-right-bg-light' : 'fletchwise-right-bg'
        }`}
      >
        <RightCanvasRings theme={theme} />
        <div className="relative z-10 mx-auto flex w-full max-w-[1180px] flex-col gap-3.5 px-4 py-4 sm:px-7">
          <p
            className={`self-start rounded-full border px-3 py-1 text-[11.5px] font-semibold ${
              isLight
                ? 'border-[#F3D08A] bg-[#FEF3C7] text-[#92400E]'
                : 'border-[#FBBF24]/30 bg-[#422E14] text-[#FBBF24]'
            }`}
          >
            Sample data · changes are not saved
          </p>

          {open.tab === 'health' && (
            <AdminHealthTab
              theme={theme}
              companies={companies}
              users={users}
              fetchRuns={SAMPLE_FETCH_RUNS}
              activity={activity}
              onOpenFailingCompanies={() => navigate('/admin/catalog?filter=failing')}
              onOpenFailedEmails={() => navigate('/admin/users?filter=failed-email')}
              onOpenActivity={() => navigate('/admin/activity')}
            />
          )}
          {open.tab === 'catalog' && (
            <AdminCatalogTab
              // The key resets the tab when it is opened again with another filter.
              key={open.filter}
              theme={theme}
              companies={companies}
              roles={roles}
              initialFilter={open.filter}
              onSaveCompany={handleSaveCompany}
              onSaveRole={handleSaveRole}
            />
          )}
          {open.tab === 'users' && (
            <AdminUsersTab
              key={open.filter}
              theme={theme}
              users={users}
              initialFilter={open.filter}
              onChange={handleChangeUser}
            />
          )}
          {open.tab === 'insights' && (
            <AdminInsightsTab
              theme={theme}
              companies={companies}
              roles={roles}
              onNotify={onNotify}
            />
          )}
          {open.tab === 'billing' && <AdminBillingTab theme={theme} users={users} />}
          {open.tab === 'activity' && (
            <AdminActivityTab theme={theme} activity={activity} onNotify={onNotify} />
          )}
        </div>
      </main>
    </div>
  );
}
