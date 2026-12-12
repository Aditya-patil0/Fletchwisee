import { lazy, Suspense } from 'react';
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
import { navigate, usePath } from '../lib/navigation';
import { getAdminStyles, type Theme } from '../lib/theme';
import { AdminBillingTab } from './AdminBillingTab';
import { AdminCatalogTab } from './AdminCatalogTab';
import type { CompanyFilter } from './AdminCompanies';
import { AdminHealthTab } from './AdminHealthTab';
import type { SampleTab } from './AdminSampleTabs';
import type { UserFilter } from './AdminUsersTab';
import { LeftPanelRings, RightCanvasRings } from './BackgroundRings';
import { FletchwiseLogoIcon } from './Icons';

interface AdminDashboardViewProps {
  theme: Theme;
  onToggleTheme: (next: Theme) => void;
  onExit: () => void;
  onNotify: (message: string) => void;
}

// The tabs that have no API yet, on sample data. Vite replaces `import.meta.env.DEV` with false in a
// production build, which leaves them out, with the made-up people in them.
const AdminSampleTabs = import.meta.env.DEV ? lazy(() => import('./AdminSampleTabs')) : null;

// The open tab, with the filter it starts on.
type OpenTab =
  | { tab: 'health' | 'billing' }
  | { tab: 'catalog'; filter: CompanyFilter }
  | { tab: SampleTab; filter: UserFilter };

const HEALTH: OpenTab = { tab: 'health' };

const SAMPLE_PAGES: Record<string, OpenTab> = {
  '/admin/users': { tab: 'users', filter: 'All' },
  '/admin/insights': { tab: 'insights', filter: 'All' },
  '/admin/activity': { tab: 'activity', filter: 'All' },
};

// Every address of the admin dashboard. '?filter=failing' opens the catalog on the failing companies.
const PAGES: Record<string, OpenTab> = {
  '/admin': HEALTH,
  '/admin/catalog': { tab: 'catalog', filter: 'All' },
  '/admin/catalog?filter=failing': { tab: 'catalog', filter: 'Failing' },
  '/admin/billing': { tab: 'billing' },
  ...(AdminSampleTabs ? SAMPLE_PAGES : {}),
};

const NAV: { label: string; icon: typeof Activity; path: string }[] = [
  { label: 'Health', icon: Activity, path: '/admin' },
  { label: 'Catalog', icon: LayoutGrid, path: '/admin/catalog' },
  { label: 'Users', icon: Users, path: '/admin/users' },
  { label: 'Insights', icon: LineChart, path: '/admin/insights' },
  { label: 'Plans & billing', icon: CreditCard, path: '/admin/billing' },
  { label: 'Activity log', icon: History, path: '/admin/activity' },
].filter(({ path }) => path in PAGES);

/**
 * The admin dashboard. App.tsx opens it only for a user with the admin role, and every admin call of the
 * API checks that role again. Health, catalog and billing use the API; the other tabs are sample data
 * in local development, and do not exist in a production build.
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
          {open.tab === 'health' && (
            <AdminHealthTab
              theme={theme}
              onOpenFailingCompanies={() => navigate('/admin/catalog?filter=failing')}
              onOpenActivity={AdminSampleTabs ? () => navigate('/admin/activity') : undefined}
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
          {AdminSampleTabs &&
            (open.tab === 'users' || open.tab === 'insights' || open.tab === 'activity') && (
              <Suspense fallback={null}>
                <AdminSampleTabs
                  theme={theme}
                  tab={open.tab}
                  userFilter={open.filter}
                  onNotify={onNotify}
                />
              </Suspense>
            )}
        </div>
      </main>
    </div>
  );
}
