import { useEffect, useState } from 'react';
import { Check, Repeat } from 'lucide-react';
import { cancelSubscription } from '../api/billing';
import { errorMessage } from '../api/client';
import type { Billing, Dashboard } from '../api/dashboard';
import { getPlanFeatures, usePlans, yearlyPrice } from '../data/plans';
import { paymentLinkFor, withPaymentLinks } from '../lib/paymentLinks';
import { getDashboardStyles, type Theme } from '../lib/theme';
import { CheckoutPage } from './CheckoutPage';
import { Dialog } from './Dialog';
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
  const yearlyPlans = billing.availableYearlyPlans ?? [];
  const yearlyMonths = billing.yearlyPriceMonths;
  const [yearly, setYearly] = useState(false);
  const availablePlans = withPaymentLinks(billing.availablePlans);
  const canBuy = availablePlans.length > 0;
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
    startWith && !hasPaidPlan && billing.availablePlans.includes(startWith) && !paymentLinkFor(startWith)
      ? startWith
      : null
  );
  // A plan with a hosted payment page: the plan chosen in onboarding asks for the same email first, then goes there.
  const [payPlan, setPayPlan] = useState<PlanId | null>(() =>
    startWith && !hasPaidPlan && paymentLinkFor(startWith) ? startWith : null
  );
  useEffect(() => {
    if (startWith) onCheckoutOpened?.();
  }, [startWith, onCheckoutOpened]);
  const payLinkOpen = payPlan ? paymentLinkFor(payPlan) : null;

  if (checkoutPlan) {
    return (
      <CheckoutPage
        theme={theme}
        plan={plans[checkoutPlan]}
        email={email}
        fullName={fullName}
        yearly={yearly && yearlyPlans.includes(checkoutPlan)}
        yearlyMonths={yearlyMonths}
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
          {canBuy || plan !== 'free'
            ? 'Prices are in Indian Rupees and include all taxes.'
            : 'Paid plans are coming soon.'}
        </p>
      </div>

      {yearlyPlans.length > 0 && (
        <div
          role="group"
          aria-label="Billing period"
          className={`inline-flex items-center self-start rounded-full border p-1 ${panel}`}
        >
          {[false, true].map((isYearly) => (
            <button
              key={String(isYearly)}
              type="button"
              aria-pressed={yearly === isYearly}
              onClick={() => setYearly(isYearly)}
              className={`flex h-8 cursor-pointer items-center gap-2 rounded-full px-4 text-[12.5px] font-semibold transition-colors ${
                yearly === isYearly ? 'bg-[#7C5CFF] text-white' : mutedText
              }`}
            >
              {isYearly ? 'Yearly' : 'Monthly'}
              {isYearly && (
                <span
                  className={`rounded-full px-2 py-[1px] text-[10.5px] font-bold ${
                    yearly ? 'bg-white/20 text-white' : isLight ? 'bg-[#DCFCE7] text-[#166534]' : 'bg-[#14532D]/60 text-[#86EFAC]'
                  }`}
                >
                  2 months free
                </span>
              )}
            </button>
          ))}
        </div>
      )}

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
          const isForSale =
            id !== 'free' && (yearly ? yearlyPlans.includes(id) : availablePlans.includes(id));
          const payLink = id !== 'free' && !yearly ? paymentLinkFor(id) : null;
          const year = id !== 'free' && yearly ? yearlyPrice(item, yearlyMonths) : null;
          return (
            <article
              key={id}
              aria-label={`${name} plan`}
              className={`flex flex-col rounded-[16px] border p-5 backdrop-blur-sm ${panel} ${
                isCurrent ? 'ring-2 ring-[#8B5CF6]' : ''
              }`}
            >
              <div className="flex items-center justify-between gap-2">
                <h2 className="text-[16px] font-bold">{name}</h2>
                {id === 'premium' && (
                  <span
                    className={`rounded-full px-2.5 py-[3px] text-[10.5px] font-bold ${
                      isLight ? 'bg-[#F1ECFF] text-[#5B21B6]' : 'bg-[#7C5CFF]/[0.2] text-[#DDD6FE]'
                    }`}
                  >
                    Most popular
                  </span>
                )}
              </div>
              <p className="mt-3 flex items-baseline gap-1.5">
                <span className="text-[30px] font-extrabold tracking-tight tabular-nums">
                  {year ? year.price : price}
                </span>
                <span className={`text-[13px] ${mutedText}`}>{year ? '/ year' : period}</span>
              </p>
              <p className={`mt-1 text-[12.5px] ${mutedText}`}>
                {year ? `${year.perMonth} a month · you save ${year.saves}` : tagline}
              </p>

              <ul
                className={`mt-4 mb-5 flex-1 space-y-2.5 border-t pt-4 text-[13px] ${
                  isLight ? 'border-[#EFEBFD]' : 'border-white/[0.08]'
                }`}
              >
                {getPlanFeatures(item).map(({ label }) => (
                  <li key={label} className="flex items-center gap-2">
                    <Check aria-hidden="true" className="h-4 w-4 shrink-0 text-[#A78BFA]" />
                    {label}
                  </li>
                ))}
              </ul>

              {isForSale && !isCurrent && !hasPaidPlan && payLink ? (
                <button
                  type="button"
                  onClick={() => setPayPlan(id)}
                  className="h-[40px] cursor-pointer rounded-[10px] bg-[#7C5CFF] text-[13px] font-bold text-white transition-colors hover:bg-[#6D4AF0] focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:ring-offset-2 focus-visible:outline-none"
                >
                  Upgrade to {name}
                </button>
              ) : isForSale && !isCurrent && !hasPaidPlan ? (
                <button
                  type="button"
                  onClick={() => setCheckoutPlan(id)}
                  className="h-[40px] cursor-pointer rounded-[10px] bg-[#7C5CFF] text-[13px] font-bold text-white transition-colors hover:bg-[#6D4AF0] focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:ring-offset-2 focus-visible:outline-none"
                >
                  Upgrade to {name}
                  {year ? ', yearly' : ''}
                </button>
              ) : (
                <p
                  className={`rounded-[10px] py-2.5 text-center text-[13px] font-semibold ${
                    isCurrent
                      ? 'bg-[#7C5CFF] text-white'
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
                        : yearly && availablePlans.includes(id)
                          ? 'Monthly only for now'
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

      {payPlan && payLinkOpen && (
        <Dialog labelledBy="pay-email-title" onClose={() => setPayPlan(null)} className="max-w-[440px] p-6">
          <h2 id="pay-email-title" className="text-[17px] font-extrabold text-[#111318]">
            Use the same email to pay
          </h2>
          <p className="mt-2 text-[13.5px] leading-relaxed text-[#5C6375]">
            On the payment page, enter the email you sign in with, so your {plans[payPlan].name} plan switches on
            automatically as soon as the payment goes through.
          </p>
          <p className="mt-3 rounded-[10px] bg-[#F4F1FF] px-3 py-2 text-[14px] font-bold break-all text-[#3B2A8C]">
            {email}
          </p>
          <div className="mt-5 flex justify-end">
            <button
              type="button"
              onClick={() => window.location.assign(payLinkOpen)}
              className="h-[40px] cursor-pointer rounded-[10px] bg-[#7C5CFF] px-8 text-[13px] font-bold text-white transition-colors hover:bg-[#6D4AF0] focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:ring-offset-2 focus-visible:outline-none"
            >
              OK
            </button>
          </div>
        </Dialog>
      )}

      {(canBuy || subscription) && (
        <section
          aria-labelledby="autopay-heading"
          className={`flex flex-col gap-3 rounded-[16px] border p-5 backdrop-blur-sm sm:flex-row sm:items-start ${panel}`}
        >
          <span
            aria-hidden="true"
            className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-[12px] ${
              isLight ? 'bg-[#F1ECFF] text-[#7C3AED]' : 'bg-[#7C5CFF]/[0.18] text-[#C4B5FD]'
            }`}
          >
            <Repeat className="h-5 w-5" />
          </span>
          <div className="min-w-0 flex-1">
            <h2 id="autopay-heading" className="text-[14.5px] font-bold">
              AutoPay
            </h2>
            <ul className={`mt-1.5 space-y-1 text-[12.5px] ${mutedText}`}>
              <li>You approve it once, with UPI, a card or net banking.</li>
              <li>Your plan then renews by itself until you turn it off here.</li>
              <li>You get a notice a day before each payment.</li>
            </ul>
          </div>
          {subscription && !isEnding && !isUnpaid && (
            <p className="shrink-0 text-[12.5px] sm:text-right">
              <span className={`block ${mutedText}`}>Next payment</span>
              <span className="font-bold tabular-nums">{formatDate(subscription.periodEnd)}</span>
            </p>
          )}
        </section>
      )}
    </div>
  );
}
