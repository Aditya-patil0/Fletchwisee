// SAMPLE history for the admin Insights tab. All of it is made up.
// It describes a bigger user base than adminData.ts, because charts need more than a few users.
import { PLANS } from './adminData';

/** One month of `subscriptions`: how many were active at its end, and what changed. */
export interface RevenueMonth {
  label: string;
  pro: number;
  premium: number;
  started: number;
  cancelled: number;
}

/** Oldest first. Active = active the month before + started - cancelled. */
export const REVENUE_MONTHS: RevenueMonth[] = [
  { label: 'Jul', pro: 9, premium: 1, started: 5, cancelled: 1 },
  { label: 'Aug', pro: 14, premium: 2, started: 7, cancelled: 1 },
  { label: 'Sep', pro: 19, premium: 3, started: 8, cancelled: 2 },
  { label: 'Oct', pro: 24, premium: 5, started: 9, cancelled: 2 },
  { label: 'Nov', pro: 31, premium: 6, started: 11, cancelled: 3 },
  { label: 'Dec', pro: 38, premium: 8, started: 12, cancelled: 3 },
];

const priceOf = (code: string) => PLANS.find((plan) => plan.code === code)?.priceInr ?? 0;

/** Revenue of a month in rupees, at today's plan prices. */
export function getRevenue(month: RevenueMonth) {
  const pro = month.pro * priceOf('pro');
  const premium = month.premium * priceOf('premium');
  return { pro, premium, total: pro + premium };
}

/** How far sign-ups get. The last number matches the paid users of the latest month. */
export const FUNNEL = { signedUp: 248, onboarded: 214 };

/** Rows of `payments`, newest first. */
export const RECENT_PAYMENTS = [
  { id: 1, name: 'Priya Sharma', plan: 'Pro', amountInr: 200, status: 'Paid', time: '2 h ago' },
  { id: 2, name: 'Rohan Verma', plan: 'Premium', amountInr: 1000, status: 'Paid', time: '4 h ago' },
  { id: 3, name: 'Vikram Reddy', plan: 'Pro', amountInr: 200, status: 'Failed', time: '1 d ago' },
  { id: 4, name: 'Meera Iyer', plan: 'Pro', amountInr: 200, status: 'Paid', time: '4 d ago' },
];

export type RunStatus = 'Success' | 'Partial' | 'Failed';

/** One day of `email_deliveries`, `jobs` and `fetch_runs`. Slots: morning, afternoon, evening. */
export interface PerformanceDay {
  label: string;
  emails: [number, number, number];
  jobsNew: number;
  /** New jobs that match at least one role. */
  jobsMatched: number;
  runs: [RunStatus, RunStatus, RunStatus];
}

const OK: PerformanceDay['runs'] = ['Success', 'Success', 'Success'];

/**
 * Oldest first. Daily emails stay under the send worker's limit of 300. The failed fetch run
 * on Dec 1 has no emails, because the fetch worker plans a slot only after a run that worked.
 */
export const PERFORMANCE_DAYS: PerformanceDay[] = [
  { label: 'Nov 26', emails: [168, 24, 27], jobsNew: 132, jobsMatched: 91, runs: OK },
  { label: 'Nov 27', emails: [171, 26, 28], jobsNew: 141, jobsMatched: 98, runs: OK },
  { label: 'Nov 28', emails: [170, 25, 30], jobsNew: 88, jobsMatched: 57, runs: ['Success', 'Success', 'Partial'] },
  { label: 'Nov 29', emails: [174, 27, 29], jobsNew: 64, jobsMatched: 45, runs: OK },
  { label: 'Nov 30', emails: [176, 28, 31], jobsNew: 149, jobsMatched: 104, runs: OK },
  { label: 'Dec 1', emails: [173, 0, 25], jobsNew: 97, jobsMatched: 66, runs: ['Success', 'Failed', 'Success'] },
  { label: 'Dec 2', emails: [178, 23, 26], jobsNew: 158, jobsMatched: 112, runs: OK },
  { label: 'Dec 3', emails: [181, 29, 33], jobsNew: 137, jobsMatched: 95, runs: OK },
  { label: 'Dec 4', emails: [180, 30, 32], jobsNew: 144, jobsMatched: 101, runs: OK },
  { label: 'Dec 5', emails: [184, 31, 34], jobsNew: 92, jobsMatched: 63, runs: ['Partial', 'Success', 'Success'] },
  { label: 'Dec 6', emails: [186, 30, 35], jobsNew: 71, jobsMatched: 48, runs: OK },
  { label: 'Dec 7', emails: [185, 32, 34], jobsNew: 161, jobsMatched: 115, runs: OK },
  { label: 'Dec 8', emails: [189, 33, 36], jobsNew: 153, jobsMatched: 108, runs: OK },
  { label: 'Dec 9', emails: [192, 34, 38], jobsNew: 149, jobsMatched: 103, runs: ['Partial', 'Success', 'Success'] },
];

/** Over the same days as PERFORMANCE_DAYS. Bounced emails were sent first; failed ones never were. */
export const EMAIL_PROBLEMS = { failed: 22, bounced: 31 };

/** Average time from `queued_at` to `sent_at`. The send worker runs every 150 seconds. */
export const AVERAGE_SEND_DELAY_SEC = 96;
