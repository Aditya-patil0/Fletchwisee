import { useSyncExternalStore } from 'react';
import type { PlanId } from '../components/ChoosePlanStep';
import { isResumeEnabled } from '../lib/features';

export interface PlanFeature {
  label: string;
  /** Shown only when resumes are switched on, see `lib/features.ts`. */
  needsResume?: boolean;
  /** Not built yet. */
  comingSoon?: boolean;
}

/** One row of the `plans` table, as the dashboard gives it (`billing.plans`). */
export interface PlanLimits {
  code: string;
  name: string;
  priceInr: number;
  /** `max_slots_per_day`. */
  alertsPerDay: number;
  /** `max_jobs_per_email`; null means all jobs. */
  jobsPerEmail: number | null;
  onDemand: boolean;
}

export interface Plan {
  id: PlanId;
  name: string;
  price: string;
  period: string;
  tagline: string;
  features: PlanFeature[];
  limits: Omit<PlanLimits, 'code' | 'name'>;
}

const PLAN_IDS: PlanId[] = ['free', 'pro', 'premium'];

/**
 * Prices and limits used only until the first dashboard answer arrives; after that every screen shows the `plans`
 * table. Nothing about plans is on screen before sign-in, so these are not normally seen.
 */
const DEFAULT_LIMITS: Record<PlanId, PlanLimits> = {
  free: {
    code: 'free',
    name: 'Free',
    priceInr: 0,
    alertsPerDay: 1,
    jobsPerEmail: 3,
    onDemand: false,
  },
  pro: {
    code: 'pro',
    name: 'Pro',
    priceInr: 399,
    alertsPerDay: 3,
    jobsPerEmail: null,
    onDemand: false,
  },
  premium: {
    code: 'premium',
    name: 'Premium',
    priceInr: 799,
    alertsPerDay: 3,
    jobsPerEmail: null,
    onDemand: true,
  },
};

/** The words of each plan, which the table does not hold. */
const COPY: Record<PlanId, { tagline: string; period: string; extra: PlanFeature[] }> = {
  free: {
    tagline: 'For casual job seekers',
    period: '/ forever',
    extra: [{ label: 'Email only' }],
  },
  pro: {
    tagline: 'Best for active job hunters',
    period: '/ month',
    extra: [{ label: 'Email alerts' }],
  },
  premium: {
    tagline: 'For maximum speed & insights',
    period: '/ month',
    extra: [{ label: 'Resume fit insights', needsResume: true, comingSoon: true }],
  },
};

/** One plan as the screens show it, built from its row in the `plans` table. */
function toPlan(id: PlanId, row: PlanLimits): Plan {
  const copy = COPY[id];
  const features: PlanFeature[] =
    id === 'premium'
      ? [{ label: 'Everything in Pro' }]
      : [
          { label: `${row.alertsPerDay} ${row.alertsPerDay === 1 ? 'alert' : 'alerts'} / day` },
          {
            label:
              row.jobsPerEmail === null
                ? 'All matching jobs'
                : `${row.jobsPerEmail} jobs per email`,
          },
        ];
  if (row.onDemand) features.push({ label: 'On-demand alerts' });
  return {
    id,
    name: row.name,
    price: `₹${row.priceInr.toLocaleString('en-IN')}`,
    period: copy.period,
    tagline: copy.tagline,
    features: [...features, ...copy.extra],
    limits: {
      priceInr: row.priceInr,
      alertsPerDay: row.alertsPerDay,
      jobsPerEmail: row.jobsPerEmail,
      onDemand: row.onDemand,
    },
  };
}

function build(rows: Record<PlanId, PlanLimits>): Record<PlanId, Plan> {
  return Object.fromEntries(PLAN_IDS.map((id) => [id, toPlan(id, rows[id])])) as Record<
    PlanId,
    Plan
  >;
}

let current = build(DEFAULT_LIMITS);
const listeners = new Set<() => void>();

/** A year costs this many months unless the API says otherwise: two months are free. */
export const YEARLY_PRICE_MONTHS = 10;

const rupees = (amount: number) => `₹${amount.toLocaleString('en-IN')}`;

/** The plan's price for a year, a month of that, and what a year saves against paying monthly. */
export function yearlyPrice(plan: Plan, months: number = YEARLY_PRICE_MONTHS) {
  const year = plan.limits.priceInr * months;
  return {
    price: rupees(year),
    perMonth: rupees(Math.floor(year / 12)),
    saves: rupees(plan.limits.priceInr * 12 - year),
    amount: year,
  };
}

/**
 * Takes the plans from a dashboard answer. A plan missing from it keeps its last values. Called by `readDashboard`,
 * so every screen follows the table after sign-in and after each save.
 */
export function setPlanLimits(rows: PlanLimits[] | undefined): void {
  if (!rows || rows.length === 0) return;
  const byId = Object.fromEntries(
    PLAN_IDS.map((id) => [
      id,
      rows.find((row) => row.code === id) ?? {
        code: id,
        name: current[id].name,
        ...current[id].limits,
      },
    ])
  ) as Record<PlanId, PlanLimits>;
  current = build(byId);
  listeners.forEach((listener) => listener());
}

/** The three plans, kept up to date with the `plans` table. */
export function usePlans(): Record<PlanId, Plan> {
  return useSyncExternalStore(
    (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    () => current
  );
}

/** For tests: back to the values used before any dashboard answer. */
export function resetPlans(): void {
  current = build(DEFAULT_LIMITS);
  listeners.forEach((listener) => listener());
}

/** The plan's features, without those that are switched off. */
export function getPlanFeatures(plan: Plan): PlanFeature[] {
  return plan.features.filter((feature) => !feature.needsResume || isResumeEnabled());
}
