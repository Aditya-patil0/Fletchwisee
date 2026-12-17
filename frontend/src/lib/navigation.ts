import { useEffect, useState } from 'react';
import type { DashboardTab } from '../components/DashboardSidebar';
import { isResumeEnabled } from './features';

/*
 * Page addresses. The app has few pages, so this small file does the work of a router:
 *   /onboarding/<step>   /dashboard/<tab>   /admin/<tab>   /unsubscribe   /legal/<page>
 */

/** The last part of each onboarding step's address, in order. */
const STEP_SLUGS = ['personal', 'preferences', 'skills', 'plan', 'alerts', 'done'];

/** Index of the final onboarding step, "All set". */
export const LAST_STEP = STEP_SLUGS.length - 1;

/** The page behind the unsubscribe link in every email. The API builds this address too (UnsubscribeLinks). */
export const UNSUBSCRIBE_PATH = '/unsubscribe';

/** The policy pages, open to everyone. Razorpay checks that each has its own address. */
export const LEGAL_PAGES = ['terms', 'privacy', 'refunds', 'contact'] as const;
export type LegalPageId = (typeof LEGAL_PAGES)[number];

export function legalPath(page: LegalPageId): string {
  return `/legal/${page}`;
}

/** The policy page at this address, or null if it is another page. */
export function legalPageFromPath(path: string): LegalPageId | null {
  return LEGAL_PAGES.find((page) => legalPath(page) === path.split('?')[0]) ?? null;
}

// Home is /dashboard itself.
const DASHBOARD_TABS: DashboardTab[] = ['jobs', 'saved', 'resume', 'alerts', 'plan', 'profile'];

// Every component that shows something based on the address.
const listeners = new Set<() => void>();

function currentPath(): string {
  const { pathname, search } = window.location;
  return (pathname.replace(/\/+$/, '') || '/') + search;
}

/** Opens a page. With `replace`, the Back button skips the page we are leaving. */
export function navigate(path: string, { replace = false } = {}): void {
  // Opening the same page again must not add a step for the Back button.
  if (path === currentPath()) return;
  if (replace) window.history.replaceState(null, '', path);
  else window.history.pushState(null, '', path);
  listeners.forEach((listener) => listener());
}

/** The current address, such as "/dashboard/jobs". Updates on `navigate` and on Back and Forward. */
export function usePath(): string {
  // Plain state, so that it changes in the same render as other state set in the same handler.
  const [path, setPath] = useState(currentPath);
  useEffect(() => {
    const update = () => setPath(currentPath());
    listeners.add(update);
    window.addEventListener('popstate', update);
    return () => {
      listeners.delete(update);
      window.removeEventListener('popstate', update);
    };
  }, []);
  return path;
}

export function stepPath(step: number): string {
  return `/onboarding/${STEP_SLUGS[step]}`;
}

/** The onboarding step at this address, or -1 if it is another page. */
export function stepFromPath(path: string): number {
  return STEP_SLUGS.findIndex((_, step) => stepPath(step) === path);
}

export function dashboardPath(tab: DashboardTab): string {
  return tab === 'home' ? '/dashboard' : `/dashboard/${tab}`;
}

/** The dashboard tab at this address. Anything unknown or switched off is the home tab. */
export function dashboardTabFromPath(path: string): DashboardTab {
  const tab = DASHBOARD_TABS.find((id) => dashboardPath(id) === path) ?? 'home';
  return tab === 'resume' && !isResumeEnabled() ? 'home' : tab;
}

/** True for the pages that need a session: onboarding, the dashboard and the admin pages. */
export function isAppPath(path: string): boolean {
  return /^\/(onboarding|dashboard|admin)(\/|\?|$)/.test(path);
}

export function isAdminPath(path: string): boolean {
  return /^\/admin(\/|\?|$)/.test(path);
}

/**
 * The page a signed-in user gets when they ask for `path`: that page if they may open it, otherwise
 * the dashboard, or the onboarding step to continue with. A step opens once the one before it is
 * complete, and the dashboard once all are.
 * @param maxCompletedStep Highest completed step; -1 means none.
 */
export function allowedPath(path: string, maxCompletedStep: number): string {
  const step = stepFromPath(path);
  if (step !== -1 && step <= maxCompletedStep + 1) return path;
  if (maxCompletedStep < LAST_STEP) return stepPath(maxCompletedStep + 1);
  return dashboardPath(dashboardTabFromPath(path));
}
