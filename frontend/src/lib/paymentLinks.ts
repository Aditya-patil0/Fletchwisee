/**
 * Hosted payment pages (Razorpay payment links) for the paid plans. Set at build time:
 * `VITE_PAYMENT_LINK_PRO` and `VITE_PAYMENT_LINK_PREMIUM`. A plan with a link is bought there: the
 * Upgrade button sends the user to it, instead of opening our own payment page. They are public addresses.
 * Only https links are used, so a wrong value can never send a user to another kind of address.
 */
import type { PlanId } from '../components/ChoosePlanStep';

export function paymentLinkFor(plan: PlanId): string | null {
  const value =
    plan === 'pro'
      ? import.meta.env.VITE_PAYMENT_LINK_PRO
      : plan === 'premium'
        ? import.meta.env.VITE_PAYMENT_LINK_PREMIUM
        : undefined;
  const link = (value ?? '').trim();
  return link.startsWith('https://') ? link : null;
}

/** The plans that can be bought now: the ones the API offers and the ones that have a payment link. */
export function withPaymentLinks(availablePlans: string[]): string[] {
  const extra = (['pro', 'premium'] as const).filter((plan) => paymentLinkFor(plan) !== null);
  return [...new Set([...availablePlans, ...extra])];
}
