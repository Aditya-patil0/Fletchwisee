import { useEffect, useState } from 'react';
import { Check } from 'lucide-react';
import { cancelSubscription } from '../api/billing';
import { errorMessage } from '../api/client';
import type { Billing, Dashboard } from '../api/dashboard';
import { getPlanFeatures, usePlans } from '../data/plans';
import { getDashboardStyles, type Theme } from '../lib/theme';
import { CheckoutPage } from './CheckoutPage';
import type { PlanId } from './ChoosePlanStep';

interface DashboardPlanTabProps {
  theme: Theme;
  plan: PlanId;
  email: string;
  fullName: string;
  billing: Billing;
  /** Called with the new dashboard when a plan was bought or cancelled. */
  onBillingChange: (dashboard: Dashboard) => void;
  /** Opens this plan's payment page at once: the paid plan chosen in onboarding. */
  checkoutPlan?: PlanId | null;
  /** Called when that payment page was opened, so it is not opened again. */
  onCheckoutOpened?: () => void;
}

const PLAN_ORDER: PlanId[] = ['free', 'pro', 'premium'];

const formatDate = (iso: string) =>
  new Date(iso).toLocaleDateString('en-IN', { day: 'numeric', month: 'short', year: 'numeric' });

/** Plan tab: the current plan, and the paid plans that can be bought, through our own payment page. */
export function DashboardPlanTab({
  theme,
  plan,
  email,
  fullName,
  billing,
  onBillingChange,
  checkoutPlan: startWith = null,
  onCheckoutOpened,
}: DashboardPlanTabProps) {
  const plans = usePlans();
  const isLight = theme === 'light';
  const { panel, mutedText } = getDashboardStyles(theme);
  const [isCancelling, setIsCancelling] = useState(false);
  const [confirmingCancel, setConfirmingCancel] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const { subscription } = billing;
  const canBuy = billing.availablePlans.length > 0;
  // Someone with a paid plan, even a cancelled one, buys again only after it ends.
  const hasPaidPlan = subscription !== null;
  const isUnpaid = subscription?.status === 'past_due';
  const isEnding =
    !isUnpaid && (subscription?.status === 'cancelled' || subscription?.cancelAtPeriodEnd === true);
  // An unpaid renewal has no paid days left: cancelling then ends the plan at once. (A state, as render must be pure.)
  const [openedAt] = useState(() => Date.now());
  const isOverdue = subscription !== null && new Date(subscription.periodEnd).getTime() <= openedAt;
  // The plan chosen in onboarding opens its payment page, if it can still be bought.
  const [checkoutPlan, setCheckoutPlan] = useState<PlanId | null>(() =>
    startWith && !hasPaidPlan && billing.availablePlans.includes(startWith) ? startWith : null
  );
  useEffect(() => {
    if (startWith) onCheckoutOpened?.();
  }, [startWith, onCheckoutOpened]);

  if (checkoutPlan) {
    return (
      <CheckoutPage
        theme={theme}
        plan={plans[checkoutPlan]}
        email={email}
        fullName={fullName}
        onActivated={onBillingChange}
        onBack={() => setCheckoutPlan(null)}
      />
    );
  }

  const cancel = async () => {
    setError(null);
    setIsCancelling(true);
    try {
      onBillingChange(await cancelSubscription());
      setConfirmingCancel(false);
    } catch (reason) {
      setError(errorMessage(reason));
    } finally {
      setIsCancelling(false);
    }
  };

  return (
    <div className="mx-auto flex w-full max-w-[1060px] flex-col gap-4">
      <div>
        <h1 className="text-[20px] font-extrabold tracking-[-0.02em]">Plan</h1>
        <p className={`mt-0.5 text-[12.5px] ${mutedText}`}>
          {canBuy || plan !== 'free' ? 'Prices are in Indian Rupees, billed monthly.' : 'Paid plans are coming soon.'}
        </p>
      </div>

      {subscription && (
        <p role="status" className={`rounded-[12px] border px-4 py-3 text-[13px] ${panel}`}>
          {isUnpaid
            ? `Your last payment did not go through. Your ${plans[subscription.plan as PlanId]?.name ?? ''} plan ends ${isOverdue ? 'soon' : `on ${formatDate(subscription.periodEnd)}`} unless it does. To pay another way or change plans, cancel it first.`
            : isEnding
              ? `Your ${plans[subscription.plan as PlanId]?.name ?? ''} plan will not renew. It stays active until ${formatDate(subscription.periodEnd)}.`
              : `Your ${plans[subscription.plan as PlanId]?.name ?? ''} plan renews on ${formatDate(subscription.periodEnd)}.`}
        </p>
      )}
      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#DC2626]">
          {error}
        </p>
      )}

      <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
        {Object.values(plans).map((item) => {
          const { id, name, price, period, tagline } = item;
          const isCurrent = plan === id;
          const isIncluded = PLAN_ORDER.indexOf(id) < PLAN_ORDER.indexOf(plan);
          const isForSale = id !== 'free' && billing.availablePlans.includes(id);
          return (
            <article
              key={id}
              aria-label={`${name} plan`}
              className={`flex flex-col rounded-[16px] border p-5 backdrop-blur-sm ${panel} ${
                isCurrent ? 'ring-2 ring-[#2563EB]' : ''
              }`}
            >
              <h2 className="text-[16px] font-bold">{name}</h2>
              <p className="mt-3 flex items-baseline gap-1.5">
                <span className="text-[30px] font-extrabold tracking-tight tabular-nums">
                  {price}
                </span>
                <span className={`text-[13px] ${mutedText}`}>{period}</span>
              </p>
              <p className={`mt-1 text-[12.5px] ${mutedText}`}>{tagline}</p>

              <ul
                className={`mt-4 mb-5 flex-1 space-y-2.5 border-t pt-4 text-[13px] ${
                  isLight ? 'border-[#EFEBFD]' : 'border-white/[0.08]'
                }`}
              >
                {getPlanFeatures(item).map(({ label }) => (
                  <li key={label} className="flex items-center gap-2">
                    <Check aria-hidden="true" className="h-4 w-4 shrink-0 text-[#3B82F6]" />
                    {label}
                  </li>
                ))}
              </ul>

              {isForSale && !isCurrent && !hasPaidPlan ? (
                <button
                  type="button"
                  onClick={() => setCheckoutPlan(id)}
                  className="h-[40px] cursor-pointer rounded-[10px] bg-[#5B45F5] text-[13px] font-bold text-white transition-colors hover:bg-[#4B37E0] focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:ring-offset-2 focus-visible:outline-none"
                >
                  Upgrade to {name}
                </button>
              ) : (
                <p
                  className={`rounded-[10px] py-2.5 text-center text-[13px] font-semibold ${
                    isCurrent
                      ? 'bg-[#2563EB] text-white'
                      : isLight
                        ? 'bg-[#EFEBFD] text-[#5E5878]'
                        : 'bg-white/10 text-[#B2A9C9]'
                  }`}
                >
                  {isCurrent
                    ? 'Current plan'
                    : isIncluded
                      ? 'Included in your plan'
                      : isForSale
                        ? 'After your plan ends'
                        : 'Coming soon'}
                </p>
              )}

              {isCurrent && subscription && !isEnding && (
                <div className="mt-3">
                  {confirmingCancel ? (
                    <div className="flex flex-col gap-2">
                      <p className={`text-[12px] ${mutedText}`}>
                        {isOverdue
                          ? 'Your plan ends now, and nothing more is charged.'
                          : `Your plan stays until ${formatDate(subscription.periodEnd)}. No refund for this period.`}
                      </p>
                      <div className="flex gap-2">
                        <button
                          type="button"
                          onClick={() => void cancel()}
                          disabled={isCancelling}
                          className="h-[36px] flex-1 cursor-pointer rounded-[9px] bg-[#DC2626] text-[12.5px] font-bold text-white hover:bg-[#B91C1C] focus-visible:ring-2 focus-visible:ring-[#DC2626] focus-visible:ring-offset-2 focus-visible:outline-none disabled:opacity-60"
                        >
                          {isCancelling ? 'Cancelling...' : 'Yes, cancel'}
                        </button>
                        <button
                          type="button"
                          onClick={() => setConfirmingCancel(false)}
                          disabled={isCancelling}
                          className={`h-[36px] flex-1 cursor-pointer rounded-[9px] border text-[12.5px] font-semibold focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:outline-none ${
                            isLight ? 'border-[#D9D3F5]' : 'border-white/[0.14]'
                          }`}
                        >
                          Keep plan
                        </button>
                      </div>
                    </div>
                  ) : (
                    <button
                      type="button"
                      onClick={() => setConfirmingCancel(true)}
                      className={`w-full cursor-pointer rounded-md py-1 text-[12.5px] font-semibold underline underline-offset-2 focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:outline-none ${mutedText}`}
                    >
                      Cancel plan
                    </button>
                  )}
                </div>
              )}
            </article>
          );
        })}
      </div>
    </div>
  );
}
