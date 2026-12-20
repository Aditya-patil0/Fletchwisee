import React from 'react';
import {
  Bell,
  Bookmark,
  Briefcase,
  CreditCard,
  FileText,
  Home,
  LogOut,
  ShieldCheck,
  Moon,
  Sun,
  User,
} from 'lucide-react';
import { isResumeEnabled } from '../lib/features';
import { FletchwiseeLogoIcon } from './Icons';
import { LeftPanelRings } from './BackgroundRings';
import type { PlanId } from './ChoosePlanStep';
import { UserAvatar } from './UserAvatar';

export type DashboardTab = 'home' | 'jobs' | 'saved' | 'resume' | 'alerts' | 'plan' | 'profile';

interface DashboardSidebarProps {
  activeTab: DashboardTab;
  onSelectTab: (tab: DashboardTab) => void;
  theme: 'dark' | 'light';
  onToggleTheme: (next: 'dark' | 'light') => void;
  plan: PlanId;
  fullName: string;
  email: string;
  photoDataUrl: string | null;
  savedCount: number;
  onLogout: () => void;
  /** Opens the admin dashboard. Only given for admins. */
  onOpenAdmin?: () => void;
}

const NAV_ITEMS: {
  id: DashboardTab;
  label: string;
  icon: React.ComponentType<{ className?: string }>;
}[] = [
  { id: 'home', label: 'Home', icon: Home },
  { id: 'jobs', label: 'Jobs', icon: Briefcase },
  { id: 'saved', label: 'Saved', icon: Bookmark },
  { id: 'resume', label: 'Resume', icon: FileText },
  { id: 'alerts', label: 'Alerts', icon: Bell },
  { id: 'plan', label: 'Plan', icon: CreditCard },
  { id: 'profile', label: 'Profile', icon: User },
];

/** Dashboard navigation: a sidebar on large screens, a top bar on small ones. */
export function DashboardSidebar({
  activeTab,
  onSelectTab,
  theme,
  onToggleTheme,
  plan,
  fullName,
  email,
  photoDataUrl,
  savedCount,
  onLogout,
  onOpenAdmin,
}: DashboardSidebarProps) {
  const isLight = theme === 'light';
  const displayName = fullName.trim() || 'Fletchwisee Member';
  const navItems = NAV_ITEMS.filter(({ id }) => id !== 'resume' || isResumeEnabled());

  const planMeta =
    plan === 'premium'
      ? {
          title: 'Premium Plan',
          quota: 'On-demand alerts',
        }
      : plan === 'pro'
        ? {
            title: 'Pro Plan',
            quota: '3 alerts a day',
          }
        : {
            title: 'Free Plan',
            quota: '1 alert a day',
          };

  return (
    <>
      {/* Desktop Left Sidebar */}
      <aside
        className={`relative hidden lg:flex w-[248px] xl:w-[258px] shrink-0 flex-col justify-between overflow-hidden border-r px-4 py-5 select-none transition-colors duration-150 ${
          isLight
            ? 'fletchwisee-left-bg-light border-[#DDD8F3] text-[#141122]'
            : 'fletchwisee-left-bg border-white/[0.08] text-white'
        }`}
      >
        <LeftPanelRings theme={theme} />

        {/* Top: Brand + Navigation */}
        <div className="relative z-10 flex flex-col">
          <button
            type="button"
            onClick={() => onSelectTab('home')}
            className="group mb-6 flex cursor-pointer items-center gap-2.5 px-2 text-left focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] rounded-lg"
          >
            <span className="inline-flex items-center justify-center drop-shadow-[0_0_12px_rgba(124,92,255,0.55)] transition-transform duration-150 group-hover:scale-105">
              <FletchwiseeLogoIcon className="h-[27px] w-[27px]" />
            </span>
            <span
              className={`text-[19px] font-bold tracking-[-0.02em] whitespace-nowrap ${
                isLight ? 'text-[#141122]' : 'text-white'
              }`}
            >
              Fletchwisee
            </span>
          </button>

          <nav aria-label="Dashboard navigation" className="space-y-1">
            {navItems.map((item) => {
              const Icon = item.icon;
              const isActive = activeTab === item.id;
              return (
                <button
                  key={item.id}
                  type="button"
                  aria-current={isActive ? 'page' : undefined}
                  onClick={() => onSelectTab(item.id)}
                  className={`group flex h-[40px] w-full cursor-pointer items-center justify-between rounded-[10px] px-3 text-[13.5px] font-semibold transition-all duration-100 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#5B45F5] ${
                    isActive
                      ? 'bg-gradient-to-r from-[#2563EB] to-[#1D4ED8] text-white shadow-[0_6px_20px_-4px_rgba(37,99,235,0.65)]'
                      : isLight
                        ? 'text-[#4B4662] hover:bg-[#5B45F5]/[0.08] hover:text-[#141122]'
                        : 'text-[#B2A9C9] hover:bg-white/[0.06] hover:text-white'
                  }`}
                >
                  <span className="flex items-center gap-2.5 whitespace-nowrap">
                    <Icon
                      className={`h-[17px] w-[17px] shrink-0 ${
                        isActive
                          ? 'text-white'
                          : isLight
                            ? 'text-[#6A6385] group-hover:text-[#4338CA]'
                            : 'text-[#8F85AA] group-hover:text-white'
                      }`}
                    />
                    <span>{item.label}</span>
                  </span>

                  {isActive && item.id === 'home' ? (
                    <span
                      aria-hidden="true"
                      className="h-2 w-2 rounded-full bg-white shadow-[0_0_8px_rgba(255,255,255,0.9)]"
                    />
                  ) : item.id === 'saved' && savedCount > 0 ? (
                    <span
                      className={`text-[11px] font-semibold tabular-nums ${
                        isActive
                          ? 'text-white/90'
                          : isLight
                            ? 'text-[#6B6488]'
                            : 'text-[#8F85AA]'
                      }`}
                    >
                      {savedCount}
                    </span>
                  ) : null}
                </button>
              );
            })}
          </nav>
        </div>

        {/* Bottom: Plan Card + Light/Dark Switch + User Info + Logout */}
        <div className="relative z-10 mt-4 space-y-3">
          {/* Active Plan Box */}
          <div
            className={`rounded-[13px] border p-3.5 transition-colors duration-150 ${
              isLight
                ? 'border-[#DFDAFA] bg-white/85 shadow-[0_6px_18px_-10px_rgba(79,70,229,0.2)] backdrop-blur-sm'
                : 'border-white/[0.09] bg-[#1E1333]/75 backdrop-blur-sm'
            }`}
          >
            <div className="flex items-center justify-between gap-2">
              <span
                className={`text-[13px] font-bold tracking-[-0.01em] ${
                  isLight ? 'text-[#141122]' : 'text-white'
                }`}
              >
                {planMeta.title}
              </span>
              <span
                className={`rounded-[5px] px-1.5 py-[2px] text-[10px] font-bold tracking-[0.04em] ${
                  plan === 'free'
                    ? isLight
                      ? 'bg-[#EDE9FE] text-[#5B21B6]'
                      : 'bg-white/10 text-[#C4B5FD]'
                    : isLight
                      ? 'bg-[#FFF0E0] text-[#C2410C]'
                      : 'bg-[#422312] text-[#FB923C]'
                }`}
              >
                ACTIVE
              </span>
            </div>
            <p
              className={`mt-1 text-[11.5px] ${
                isLight ? 'text-[#5E5878]' : 'text-[#9F96B8]'
              }`}
            >
              {planMeta.quota}
            </p>
          </div>

          {/* Segmented Light / Dark Mode Switch */}
          <div
            role="group"
            aria-label="Color theme"
            className={`grid grid-cols-2 rounded-[11px] border p-1 transition-colors duration-150 ${
              isLight
                ? 'border-[#DFDAFA] bg-[#ECE8FA]'
                : 'border-white/[0.08] bg-[#160D28]/90'
            }`}
          >
            <button
              type="button"
              aria-pressed={isLight}
              aria-label="Light mode"
              onClick={() => onToggleTheme('light')}
              className={`flex h-[32px] cursor-pointer items-center justify-center gap-1.5 rounded-[8px] text-[12px] font-semibold transition-all duration-150 ${
                isLight
                  ? 'bg-white text-[#4F46E5] shadow-[0_2px_8px_rgba(79,70,229,0.16)]'
                  : 'text-[#7C7396] hover:text-[#D1C9E6]'
              }`}
            >
              <Sun className="h-[15px] w-[15px]" />
            </button>
            <button
              type="button"
              aria-pressed={!isLight}
              aria-label="Dark mode"
              onClick={() => onToggleTheme('dark')}
              className={`flex h-[32px] cursor-pointer items-center justify-center gap-1.5 rounded-[8px] text-[12px] font-semibold transition-all duration-150 ${
                !isLight
                  ? 'bg-[#2B1D47] text-white shadow-[0_2px_8px_rgba(0,0,0,0.35)]'
                  : 'text-[#766E92] hover:text-[#141122]'
              }`}
            >
              <Moon className="h-[15px] w-[15px]" />
            </button>
          </div>

          {/* User Profile Footer */}
          <div className="pt-1">
            <div className="flex items-center gap-2.5 p-1.5">
              <UserAvatar name={displayName} photoDataUrl={photoDataUrl} />
              <div className="min-w-0 flex-1">
                <p
                  className={`truncate text-[13px] font-bold leading-tight ${
                    isLight ? 'text-[#141122]' : 'text-white'
                  }`}
                >
                  {displayName}
                </p>
                <p
                  className={`truncate text-[11.5px] leading-tight mt-0.5 ${
                    isLight ? 'text-[#645E7D]' : 'text-[#8E85A8]'
                  }`}
                >
                  {email}
                </p>
              </div>
            </div>

            {onOpenAdmin && (
              <button
                type="button"
                onClick={onOpenAdmin}
                className={`mt-1.5 flex h-[34px] w-full cursor-pointer items-center gap-2 rounded-[9px] px-2.5 text-[12.5px] font-semibold transition-colors ${
                  isLight
                    ? 'text-[#5C5675] hover:bg-[#EFEBFD] hover:text-[#141122]'
                    : 'text-[#9F96B8] hover:bg-white/[0.06] hover:text-white'
                }`}
              >
                <ShieldCheck className="h-[15px] w-[15px]" />
                <span>Admin</span>
              </button>
            )}
            <button
              type="button"
              onClick={onLogout}
              className={`mt-1.5 flex h-[34px] w-full cursor-pointer items-center gap-2 rounded-[9px] px-2.5 text-[12.5px] font-semibold transition-colors ${
                isLight
                  ? 'text-[#5C5675] hover:bg-[#FEE2E2]/70 hover:text-[#DC2626]'
                  : 'text-[#9F96B8] hover:bg-white/[0.06] hover:text-white'
              }`}
            >
              <LogOut className="h-[15px] w-[15px]" />
              <span>Logout</span>
            </button>
          </div>
        </div>
      </aside>

      {/* Mobile / Tablet Compact Top Bar + Horizontal Nav */}
      <header
        className={`relative z-30 flex flex-col gap-2 border-b px-4 py-2.5 lg:hidden ${
          isLight
            ? 'fletchwisee-left-bg-light border-[#DFDAFA] text-[#141122]'
            : 'fletchwisee-left-bg border-white/[0.08] text-white'
        }`}
      >
        <div className="flex items-center justify-between gap-3">
          <button
            type="button"
            onClick={() => onSelectTab('home')}
            className="flex items-center gap-2 cursor-pointer"
          >
            <FletchwiseeLogoIcon className="h-6 w-6" />
            <span className="text-[17px] font-bold tracking-[-0.02em]">Fletchwisee</span>
          </button>

          <div className="flex items-center gap-2">
            <button
              type="button"
              aria-label={isLight ? 'Switch to dark mode' : 'Switch to light mode'}
              onClick={() => onToggleTheme(isLight ? 'dark' : 'light')}
              className={`flex h-8 w-8 cursor-pointer items-center justify-center rounded-lg border transition-colors ${
                isLight
                  ? 'border-[#DFDAFA] bg-white text-[#4F46E5]'
                  : 'border-white/10 bg-white/[0.06] text-white'
              }`}
            >
              {isLight ? <Moon className="h-4 w-4" /> : <Sun className="h-4 w-4" />}
            </button>
            {onOpenAdmin && (
              <button
                type="button"
                onClick={onOpenAdmin}
                aria-label="Admin"
                className={`flex h-8 w-8 cursor-pointer items-center justify-center rounded-lg border transition-colors ${
                  isLight
                    ? 'border-[#DFDAFA] bg-white text-[#5C5675]'
                    : 'border-white/10 bg-white/[0.06] text-[#B2A9C9]'
                }`}
              >
                <ShieldCheck className="h-4 w-4" />
              </button>
            )}
            <button
              type="button"
              onClick={onLogout}
              aria-label="Logout"
              className={`flex h-8 w-8 cursor-pointer items-center justify-center rounded-lg border transition-colors ${
                isLight
                  ? 'border-[#DFDAFA] bg-white text-[#5C5675]'
                  : 'border-white/10 bg-white/[0.06] text-[#B2A9C9]'
              }`}
            >
              <LogOut className="h-4 w-4" />
            </button>
          </div>
        </div>

        <nav
          aria-label="Dashboard navigation"
          className="flex items-center gap-1 overflow-x-auto pb-0.5"
        >
          {navItems.map((item) => {
            const Icon = item.icon;
            const isActive = activeTab === item.id;
            return (
              <button
                key={item.id}
                type="button"
                aria-current={isActive ? 'page' : undefined}
                onClick={() => onSelectTab(item.id)}
                className={`inline-flex shrink-0 cursor-pointer items-center gap-1.5 rounded-lg px-2.5 py-1.5 text-[12px] font-semibold whitespace-nowrap transition-colors ${
                  isActive
                    ? 'bg-[#2563EB] text-white'
                    : isLight
                      ? 'text-[#554F6E] hover:bg-[#5B45F5]/10'
                      : 'text-[#B2A9C9] hover:bg-white/[0.07]'
                }`}
              >
                <Icon className="h-3.5 w-3.5" />
                <span>{item.label}</span>
              </button>
            );
          })}
        </nav>
      </header>
    </>
  );
}
