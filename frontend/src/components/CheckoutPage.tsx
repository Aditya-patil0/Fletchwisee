import { useEffect, useRef, useState } from 'react';
import { ArrowLeft, Check, Loader2, ShieldCheck } from 'lucide-react';
import { startSubscription } from '../api/billing';
import { errorMessage } from '../api/client';
import { getDashboard, type Dashboard } from '../api/dashboard';
import { getPlanFeatures, yearlyPrice, type Plan } from '../data/plans';
import { openCheckout } from '../lib/razorpay';
import { legalPath } from '../lib/navigation';
import { getDashboardStyles, type Theme } from '../lib/theme';
import { getBusinessDetails } from '../lib/business';
import { FletchwiseeLogoIcon } from './Icons';

interface CheckoutPageProps {
  theme: Theme;
  plan: Plan;
  email: string;
  fullName: string;
  /** True to pay for a year at once. */
  yearly?: boolean;
  /** A year costs this many months. */
  yearlyMonths?: number;
  /** Called when the plan is active, with the new dashboard. */
  onActivated: (dashboard: Dashboard) => void;
  onBack: () => void;
}

type Step = 'ready' | 'starting' | 'confirming' | 'active' | 'late';

// The webhook usually arrives within seconds. After this long we stop waiting and say so.
const POLL_MS = 2_000;
const GIVE_UP_MS = 90_000;

/**
 * Our own payment page. It shows what is bought and for how much, then opens Razorpay's window for the payment itself.
 * The plan changes through Razorpay's webhook, so after paying this page waits until the dashboard shows the new plan.
 */
export function CheckoutPage({
  theme,
  plan,
  email,
  fullName,
  yearly = false,
  yearlyMonths,
  onActivated,
  onBack,
}: CheckoutPageProps) {
  const isLight = theme === 'light';
  const price = yearly ? yearlyPrice(plan, yearlyMonths).price : plan.price;
  const { panel, mutedText } = getDashboardStyles(theme);
  const [step, setStep] = useState<Step>('ready');
  const [error, setError] = useState<string | null>(null);
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined);
  // Set when the page closes, so a payment that finishes afterwards does not touch a page that is gone.
  const closed = useRef(false);

  useEffect(
    () => () => {
      closed.current = true;
      clearTimeout(timer.current);
    },
    []
  );

  const waitForPlan = (startedAt: number) => {
    timer.current = setTimeout(async () => {
      const dashboard = await getDashboard();
      if (closed.current) return;
      if (dashboard?.user.plan === plan.id) {
        onActivated(dashboard);
        setStep('active');
      } else if (Date.now() - startedAt > GIVE_UP_MS) {
        setStep('late');
      } else {
        waitForPlan(startedAt);
      }
    }, POLL_MS);
  };

  const pay = async () => {
    setError(null);
    setStep('starting');
    try {
      const { keyId, subscriptionId } = await startSubscription(plan.id, yearly ? 'yearly' : 'monthly');
      const result = await openCheckout({
        keyId,
        subscriptionId,
        description: `Fletchwisee ${plan.name}, monthly`,
        email,
        fullName,
      });
      if (closed.current) return;
      if (result === 'paid') {
        setStep('confirming');
        waitForPlan(Date.now());
      } else {
        setStep('ready');
      }
    } catch (reason) {
      if (closed.current) return;
      setError(errorMessage(reason));
      setStep('ready');
    }
  };

  const busy = step === 'starting' || step === 'confirming';
  const divider = isLight ? 'border-[#EFEBFD]' : 'border-white/[0.08]';

  return (
    <div className="mx-auto flex w-full max-w-[1060px] flex-col gap-4">
      <div>
        <button
          type="button"
          onClick={onBack}
          disabled={busy}
          className={`mb-3 inline-flex cursor-pointer items-center gap-1.5 rounded-md text-[13px] font-semibold focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:outline-none disabled:cursor-not-allowed disabled:opacity-50 ${mutedText}`}
        >
          <ArrowLeft aria-hidden="true" className="h-4 w-4" />
          Back to plans
        </button>
        <div className="flex items-center gap-2.5">
          <FletchwiseeLogoIcon className="h-8 w-8" />
          <span className="text-[18px] font-extrabold tracking-[-0.02em]">Fletchwisee</span>
        </div>
      </div>

      <div className="grid grid-cols-1 gap-4 md:grid-cols-[1fr_400px]">
        <section
          aria-labelledby="checkout-plan-heading"
          className={`rounded-[16px] border p-6 backdrop-blur-sm ${panel}`}
        >
          <p className={`text-[12px] font-semibold tracking-[0.08em] uppercase ${mutedText}`}>
            Upgrade to
          </p>
          <h1
            id="checkout-plan-heading"
            className="mt-1 text-[26px] font-extrabold tracking-[-0.03em]"
          >
            Fletchwisee {plan.name}
          </h1>
          <p className={`mt-1 text-[13px] ${mutedText}`}>{plan.tagline}</p>

          <p className="mt-5 flex items-baseline gap-1.5">
            <span className="text-[38px] font-extrabold tracking-tight tabular-nums">
              {price}
            </span>
            <span className={`text-[14px] ${mutedText}`}>{yearly ? '/ year' : plan.period}</span>
          </p>

          <ul className={`mt-5 space-y-3 border-t pt-5 text-[14px] ${divider}`}>
            {getPlanFeatures(plan).map(({ label }) => (
              <li key={label} className="flex items-center gap-2.5">
                <Check aria-hidden="true" className="h-4 w-4 shrink-0 text-[#8B6BFF]" />
                {label}
              </li>
            ))}
          </ul>
        </section>

        <section
          aria-labelledby="checkout-pay-heading"
          className={`rounded-[16px] border p-6 backdrop-blur-sm ${panel}`}
        >
          {step === 'active' ? (
            <div role="status" className="flex flex-col items-center gap-3 py-6 text-center">
              <span className="flex h-12 w-12 items-center justify-center rounded-full bg-[#34D399]/15">
                <Check aria-hidden="true" className="h-6 w-6 text-[#34D399]" />
              </span>
              <h2 id="checkout-pay-heading" className="text-[18px] font-extrabold">
                You are on {plan.name}
              </h2>
              <p className={`text-[13px] ${mutedText}`}>
                Payment received. Razorpay has emailed you a receipt.
              </p>
              <button
                type="button"
                onClick={onBack}
                className="mt-2 h-[42px] w-full cursor-pointer rounded-[10px] bg-[#5B45F5] text-[14px] font-bold text-white hover:bg-[#4B37E0] focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:ring-offset-2 focus-visible:outline-none"
              >
                Done
              </button>
            </div>
          ) : (
            <>
              <h2 id="checkout-pay-heading" className="text-[17px] font-extrabold">
                Payment details
              </h2>
              <dl
                className={`mt-4 divide-y text-[13.5px] ${isLight ? 'divide-[#EFEBFD]' : 'divide-white/[0.08]'}`}
              >
                <div className="flex items-center justify-between gap-4 py-3">
                  <dt className={mutedText}>Account</dt>
                  <dd className="min-w-0 truncate font-semibold">{email}</dd>
                </div>
                <div className="flex items-center justify-between gap-4 py-3">
                  <dt className={mutedText}>Plan</dt>
                  <dd className="font-semibold">
                    {plan.name}, {yearly ? 'yearly' : 'monthly'}
                  </dd>
                </div>
                <div className="flex items-center justify-between gap-4 py-3">
                  <dt className={mutedText}>Total today</dt>
                  <dd className="text-[16px] font-extrabold tabular-nums">{price}</dd>
                </div>
              </dl>
              <p className={`mt-1 text-[12px] leading-relaxed ${mutedText}`}>
                AutoPay renews it every {yearly ? 'year' : 'month'} until you turn it off, and you get a
                notice a day before each payment. You can cancel any time from the Plan tab, and
                the plan stays active until the end of the period you paid for. Payments are not
                refunded once a period has started. See the{' '}
                <a
                  href={legalPath('terms')}
                  target="_blank"
                  rel="noreferrer"
                  className="font-semibold underline"
                >
                  Terms
                </a>{' '}
                and the{' '}
                <a
                  href={legalPath('refunds')}
                  target="_blank"
                  rel="noreferrer"
                  className="font-semibold underline"
                >
                  Cancellation &amp; Refund Policy
                </a>
                .
              </p>

              <button
                type="button"
                onClick={() => void pay()}
                disabled={busy}
                className="mt-5 flex h-[46px] w-full cursor-pointer items-center justify-center gap-2 rounded-[10px] bg-[#5B45F5] text-[14.5px] font-bold text-white shadow-[0_10px_24px_-10px_rgba(91,69,245,0.8)] transition-colors hover:bg-[#4B37E0] focus-visible:ring-2 focus-visible:ring-[#7C5CFF] focus-visible:ring-offset-2 focus-visible:outline-none disabled:cursor-not-allowed disabled:opacity-70"
              >
                {busy && <Loader2 aria-hidden="true" className="h-4 w-4 animate-spin" />}
                {step === 'starting'
                  ? 'Opening payment...'
                  : step === 'confirming'
                    ? 'Confirming your payment...'
                    : `Pay ${price} securely`}
              </button>

              <div aria-live="polite" className="mt-3 min-h-[20px] text-[13px]">
                {error && (
                  <p role="alert" className="font-medium text-[#F87171]">
                    {error}
                  </p>
                )}
                {step === 'confirming' && (
                  <p className={mutedText}>This takes a few seconds. Please keep this page open.</p>
                )}
                {step === 'late' && (
                  <p role="status" className="font-medium text-[#FBBF24]">
                    We have not heard from the bank yet. If money left your account, your plan will
                    switch on within a few minutes. Reload the page, or write to{' '}
                    {getBusinessDetails().email || 'us (see Contact)'} with the payment id.
                  </p>
                )}
              </div>

              <p className={`mt-3 flex items-start gap-2 text-[12px] leading-relaxed ${mutedText}`}>
                <ShieldCheck
                  aria-hidden="true"
                  className="mt-0.5 h-4 w-4 shrink-0 text-[#34D399]"
                />
                Paid through Razorpay with UPI, cards or net banking. We never see your card or UPI
                details.
              </p>
            </>
          )}
        </section>
      </div>
    </div>
  );
}
