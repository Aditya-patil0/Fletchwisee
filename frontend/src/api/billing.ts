import type { PlanId } from '../components/ChoosePlanStep';
import { readDashboard, type Dashboard } from './dashboard';
import { send } from './client';

/** What Razorpay's checkout needs to charge a plan. */
export interface Subscription {
  keyId: string;
  subscriptionId: string;
}

export type BillingPeriod = 'monthly' | 'yearly';

/** Starts a monthly or yearly subscription. Nothing is charged until the user pays in Razorpay's window. */
export async function startSubscription(plan: PlanId, period: BillingPeriod = 'monthly'): Promise<Subscription> {
  return (await send('/api/billing/subscribe', { body: { plan, period } })).json();
}

/** Stops renewal at the end of the paid period. Returns the new dashboard. */
export async function cancelSubscription(): Promise<Dashboard> {
  return readDashboard(await send('/api/billing/cancel'));
}
