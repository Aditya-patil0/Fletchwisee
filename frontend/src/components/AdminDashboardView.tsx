import {
  Activity,
  ArrowUpRight,
  CreditCard,
  History,
  LayoutGrid,
  LineChart,
  Moon,
  SlidersHorizontal,
  Sun,
  Users,
} from 'lucide-react';
import { navigate, usePath } from '../lib/navigation';
import { getAdminStyles, type Theme } from '../lib/theme';
import { AdminBillingTab } from './AdminBillingTab';
import { AdminCatalogTab } from './AdminCatalogTab';
import type { CompanyFilter } from './AdminCompanies';
import { AdminActivityTab } from './AdminActivityTab';
import { AdminHealthTab } from './AdminHealthTab';
import { AdminInsightsTab } from './AdminInsightsTab';
import { AdminSettingsTab } from './AdminSettingsTab';
import { AdminUsersTab, type UserFilter } from './AdminUsersTab';
import { LeftPanelRings, RightCanvasRings } from './BackgroundRings';
import { FletchwiseeLogoIcon } from './Icons';

interface AdminDashboardViewProps {
  theme: Theme;
  /** The signed-in admin. Their own admin access and account cannot be removed or disabled from the Users tab. */
  currentUserId?: string;
  onToggleTheme: (next: Theme) => void;
  onExit: () => void;
  onNotify: (message: string) => void;
}

// The open tab, with the filter it starts on.
type OpenTab =
  | { tab: 'health' | 'billing' | 'activity' | 'insights' | 'settings' }
  | { tab: 'catalog'; filter: CompanyFilter }
  | { tab: 'users'; filter: UserFilter };

const HEALTH: OpenTab = { tab: 'health' };

// Every address of the admin dashboard. The ones with '?filter=' open a list on a filter already chosen.
const PAGES: Record<string, OpenTab> = {
  '/admin': HEALTH,
  '/admin/catalog': { tab: 'catalog', filter: 'All' },
  '/admin/catalog?filter=failing': { tab: 'catalog', filter: 'Failing' },
  '/admin/users': { tab: 'users', filter: 'All' },
  '/admin/users?filter=failed-email': { tab: 'users', filter: 'Failed email' },
  '/admin/billing': { tab: 'billing' },
  '/admin/activity': { tab: 'activity' },
  '/admin/insights': { tab: 'insights' },
  '/admin/settings': { tab: 'settings' },
  // The name of this page until it also got the job search APIs.
  '/admin/limits': { tab: 'settings' },
};

const NAV: { label: string; icon: typeof Activity; path: string }[] = [
  { label: 'Health', icon: Activity, path: '/admin' },
  { label: 'Catalog', icon: LayoutGrid, path: '/admin/catalog' },
  { label: 'Users', icon: Users, path: '/admin/users' },
  { label: 'Insights', icon: LineChart, path: '/admin/insights' },
  { label: 'Plans & billing', icon: CreditCard, path: '/admin/billing' },
  { label: 'Settings', icon: SlidersHorizontal, path: '/admin/settings' },
  { label: 'Activity log', icon: History, path: '/admin/activity' },
].filter(({ path }) => path in PAGES);

/**
 * The admin dashboard. App.tsx opens it only for a user with the admin role, and every admin call of the
 * API checks that role again. Every tab uses the API.
 */
export default function AdminDashboardView({
  theme,
  currentUserId,
  onToggleTheme,
  onExit,
  onNotify,
}: AdminDashboardViewProps) {
  const { button, divider } = getAdminStyles(theme);
  const isLight = theme === 'light';
  const open = PAGES[usePath()] ?? HEALTH;
  return (
    <div
      className={`flex min-h-screen w-full flex-col lg:h-screen lg:flex-row lg:overflow-hidden ${
        isLight ? 'bg-[#F4F2FC] text-[#141122]' : 'bg-[#140B21] text-white'
      }`}
    >
      {/* A sidebar on desktop, a header on smaller screens. */}
      <aside
        className={`relative flex shrink-0 flex-col gap-3 overflow-hidden border-b px-4 py-3 lg:w-[240px] lg:gap-6 lg:border-r lg:border-b-0 lg:py-5 ${divider} ${
          isLight ? 'fletchwisee-left-bg-light' : 'fletchwisee-left-bg'
        }`}
      >
        <LeftPanelRings theme={theme} />
        <div className="relative z-10 flex items-center gap-2 lg:px-2">
          <FletchwiseeLogoIcon className="h-[26px] w-[26px]" />
          <span className="text-[18px] font-bold tracking-[-0.02em]">Fletchwisee</span>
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
          isLight ? 'fletchwisee-right-bg-light' : 'fletchwisee-right-bg'
        }`}
      >
        <RightCanvasRings theme={theme} />
        <div
          className={`relative z-10 mx-auto flex w-full flex-col gap-3.5 px-4 py-4 ${
            open.tab === 'settings' ? 'max-w-[1560px] sm:px-5' : 'max-w-[1180px] sm:px-7'
          }`}
        >
          {open.tab === 'health' && (
            <AdminHealthTab
              theme={theme}
              onOpenFailingCompanies={() => navigate('/admin/catalog?filter=failing')}
              onOpenFailedEmails={() => navigate('/admin/users?filter=failed-email')}
              onOpenActivity={() => navigate('/admin/activity')}
              onNotify={onNotify}
            />
          )}
          {open.tab === 'catalog' && (
            <AdminCatalogTab
              // The key resets the tab when it is opened again with another filter.
              key={open.filter}
              theme={theme}
              initialFilter={open.filter}
              onNotify={onNotify}
            />
          )}
          {open.tab === 'billing' && <AdminBillingTab theme={theme} />}
          {open.tab === 'users' && (
            <AdminUsersTab
              key={open.filter}
              theme={theme}
              initialFilter={open.filter}
              currentUserId={currentUserId}
              onNotify={onNotify}
            />
          )}
          {open.tab === 'activity' && <AdminActivityTab theme={theme} onNotify={onNotify} />}
          {open.tab === 'insights' && <AdminInsightsTab theme={theme} onNotify={onNotify} />}
          {open.tab === 'settings' && <AdminSettingsTab theme={theme} onNotify={onNotify} />}
        </div>
      </main>
    </div>
  );
}
