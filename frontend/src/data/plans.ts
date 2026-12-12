import type { PlanId } from '../components/ChoosePlanStep';
import { isResumeEnabled } from '../lib/features';

export interface PlanFeature {
  label: string;
  /** Shown only when resumes are switched on, see `lib/features.ts`. */
  needsResume?: boolean;
  /** Not built yet. */
  comingSoon?: boolean;
}

export interface Plan {
  id: PlanId;
  name: string;
  price: string;
  period: string;
  tagline: string;
  features: PlanFeature[];
  /** The plan's row in the `plans` table, for the admin's billing tab. */
  limits: {
    priceInr: number;
    /** `max_slots_per_day`. */
    alertsPerDay: number;
    /** `max_jobs_per_email`; null means all jobs. */
    jobsPerEmail: number | null;
    onDemand: boolean;
  };
}

/** The plans as shown to users. Prices and limits must match the `plans` table. See docs/frontend.md. */
export const PLANS: Record<PlanId, Plan> = {
  free: {
    id: 'free',
    name: 'Free',
    price: '₹0',
    period: '/ forever',
    tagline: 'For casual job seekers',
    features: [{ label: '1 alert / day' }, { label: '4 jobs per email' }, { label: 'Email only' }],
    limits: { priceInr: 0, alertsPerDay: 1, jobsPerEmail: 4, onDemand: false },
  },
  pro: {
    id: 'pro',
    name: 'Pro',
    price: '₹200',
    period: '/ month',
    tagline: 'Best for active job hunters',
    features: [
      { label: '3 alerts / day' },
      { label: 'All matching jobs' },
      { label: 'Email + WhatsApp + SMS' },
    ],
    limits: { priceInr: 200, alertsPerDay: 3, jobsPerEmail: null, onDemand: false },
  },
  premium: {
    id: 'premium',
    name: 'Premium',
    price: '₹1,000',
    period: '/ month',
    tagline: 'For maximum speed & insights',
    features: [
      { label: 'Everything in Pro' },
      { label: 'On-demand alerts' },
      { label: 'Resume fit insights', needsResume: true, comingSoon: true },
    ],
    limits: { priceInr: 1000, alertsPerDay: 3, jobsPerEmail: null, onDemand: true },
  },
};

/** The plan's features, without those that are switched off. */
export function getPlanFeatures(plan: Plan): PlanFeature[] {
  return plan.features.filter((feature) => !feature.needsResume || isResumeEnabled());
}
