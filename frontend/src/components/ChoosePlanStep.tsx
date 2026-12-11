import { ArrowLeft, Check } from 'lucide-react';
import { isResumeEnabled } from '../lib/features';

export type PlanId = 'free' | 'pro' | 'premium';

interface ChoosePlanStepProps {
  firstName: string;
  /** The saved choice, or null before one is made. */
  selectedPlan: PlanId | null;
  onSelectPlan: (plan: PlanId) => void;
  onBack: () => void;
}

/** Stands in for the buy button until billing exists. */
function ComingSoonButton() {
  return (
    <button
      type="button"
      disabled
      className="mt-7 flex h-[44px] w-full cursor-not-allowed items-center justify-center rounded-[10px] border border-[#E2E6EF] bg-[#F3F4F8] px-4 text-[14px] font-semibold text-[#5F6678] whitespace-nowrap"
    >
      Coming soon
    </button>
  );
}

/**
 * Onboarding step 4: plan choice. Only Free can be chosen; Pro and Premium are shown for information.
 * Prices and limits are fixed text that must match the `plans` table. See docs/frontend.md.
 */
export function ChoosePlanStep({
  firstName,
  selectedPlan,
  onSelectPlan,
  onBack,
}: ChoosePlanStepProps) {
  const cleanName = firstName.trim();
  const headingText = cleanName
    ? `Pick how fast you want jobs, ${cleanName}`
    : 'Pick how fast you want jobs';

  return (
    <div className="w-full max-w-[884px] text-left">
      {/* Header */}
      <div>
        <h2
          id="choose-plan-heading"
          className="text-[25px] sm:text-[30px] font-extrabold leading-[1.18] tracking-[-0.025em] text-white"
        >
          {headingText}
        </h2>
        <p className="mt-1.5 text-[14.5px] font-normal text-[#9B92B2]">
          Start free today. Paid plans are coming soon.
        </p>
      </div>

      {/* 3-Column Pricing Cards Grid */}
      <div className="mt-7 grid grid-cols-1 items-stretch gap-5 md:grid-cols-3">
        {/* 1. FREE PLAN */}
        <article
          className={`flex flex-col justify-between rounded-[16px] bg-white p-6 text-[#14171F] shadow-[0_20px_50px_-14px_rgba(6,2,18,0.62)] transition-all duration-150 hover:-translate-y-0.5 sm:p-7 ${
            selectedPlan === 'free' ? 'ring-2 ring-[#22B567]' : ''
          }`}
        >
          <div>
            <div className="flex min-h-[26px] items-center justify-between gap-2">
              <h3 className="text-[17px] font-bold text-[#14171F]">Free</h3>
            </div>

            <div className="mt-2 flex items-baseline gap-1.5">
              <span className="text-[34px] font-extrabold leading-none tracking-[-0.03em] tabular-nums text-[#111318]">
                ₹0
              </span>
              <span className="text-[14px] font-normal text-[#7B8294]">/ forever</span>
            </div>

            <p className="mt-2.5 text-[13.5px] text-[#646A7A]">For casual job seekers</p>

            <div className="my-5 h-px w-full bg-[#ECEEF4]" />

            <ul className="space-y-3 text-[13.5px] text-[#2A303E]">
              <li className="flex items-start gap-2.5">
                <Check
                  className="mt-0.5 h-4 w-4 shrink-0 text-[#22A055] stroke-[2.4]"
                  aria-hidden="true"
                />
                <span>1 alert / day</span>
              </li>
              <li className="flex items-start gap-2.5">
                <Check
                  className="mt-0.5 h-4 w-4 shrink-0 text-[#22A055] stroke-[2.4]"
                  aria-hidden="true"
                />
                <span>4 jobs per email</span>
              </li>
              <li className="flex items-start gap-2.5">
                <Check
                  className="mt-0.5 h-4 w-4 shrink-0 text-[#22A055] stroke-[2.4]"
                  aria-hidden="true"
                />
                <span>Email only</span>
              </li>
            </ul>
          </div>

          <button
            type="button"
            onClick={() => onSelectPlan('free')}
            className={`mt-7 flex h-[44px] w-full cursor-pointer items-center justify-center gap-2 rounded-[10px] border px-4 text-[14px] font-semibold transition-all duration-150 active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#5B45F5] focus-visible:ring-offset-2 whitespace-nowrap ${
              selectedPlan === 'free'
                ? 'border-[#22A055] bg-[#F0FDF4] text-[#15803D]'
                : 'border-[#D5DAE5] bg-white text-[#181C26] hover:border-[#B6BFCE] hover:bg-[#F7F8FB]'
            }`}
          >
            {selectedPlan === 'free' ? (
              <>
                <Check className="h-4 w-4 stroke-[2.5]" aria-hidden="true" />
                <span>Selected Free</span>
              </>
            ) : (
              'Continue free'
            )}
          </button>
        </article>

        {/* 2. PRO PLAN (Most Popular — Featured Glowing Cobalt Card) */}
        <article className="flex flex-col justify-between rounded-[16px] bg-white p-6 text-[#14171F] ring-2 ring-[#2563EB] shadow-[0_0_32px_rgba(37,99,235,0.46),0_22px_52px_-14px_rgba(6,2,18,0.68)] sm:p-7">
          <div>
            <div className="flex min-h-[26px] items-center justify-between gap-2">
              <h3 className="text-[17px] font-bold text-[#14171F]">Pro</h3>
              <span className="inline-flex shrink-0 items-center rounded-full bg-[#F97316] px-2.5 py-[3px] text-[11px] font-semibold text-white whitespace-nowrap">
                Most popular
              </span>
            </div>

            <div className="mt-2 flex items-baseline gap-1.5">
              <span className="text-[34px] font-extrabold leading-none tracking-[-0.03em] tabular-nums text-[#111318]">
                ₹200
              </span>
              <span className="text-[14px] font-normal text-[#7B8294]">/ month</span>
            </div>

            <p className="mt-2.5 text-[13.5px] text-[#646A7A]">Best for active job hunters</p>

            <div className="my-5 h-px w-full bg-[#ECEEF4]" />

            <ul className="space-y-3 text-[13.5px] text-[#2A303E]">
              <li className="flex items-start gap-2.5">
                <Check
                  className="mt-0.5 h-4 w-4 shrink-0 text-[#2563EB] stroke-[2.4]"
                  aria-hidden="true"
                />
                <span>3 alerts / day</span>
              </li>
              <li className="flex items-start gap-2.5">
                <Check
                  className="mt-0.5 h-4 w-4 shrink-0 text-[#2563EB] stroke-[2.4]"
                  aria-hidden="true"
                />
                <span>All matching jobs</span>
              </li>
              <li className="flex items-start gap-2.5">
                <Check
                  className="mt-0.5 h-4 w-4 shrink-0 text-[#2563EB] stroke-[2.4]"
                  aria-hidden="true"
                />
                <span>Email + WhatsApp + SMS</span>
              </li>
            </ul>
          </div>

          <ComingSoonButton />
        </article>

        {/* 3. PREMIUM PLAN */}
        <article className="flex flex-col justify-between rounded-[16px] bg-white p-6 text-[#14171F] shadow-[0_20px_50px_-14px_rgba(6,2,18,0.62)] sm:p-7">
          <div>
            <div className="flex min-h-[26px] items-center justify-between gap-2">
              <h3 className="text-[17px] font-bold text-[#14171F]">Premium</h3>
            </div>

            <div className="mt-2 flex items-baseline gap-1.5">
              <span className="text-[34px] font-extrabold leading-none tracking-[-0.03em] tabular-nums text-[#111318]">
                ₹1,000
              </span>
              <span className="text-[14px] font-normal text-[#7B8294]">/ month</span>
            </div>

            <p className="mt-2.5 text-[13.5px] text-[#646A7A]">For maximum speed &amp; insights</p>

            <div className="my-5 h-px w-full bg-[#ECEEF4]" />

            <ul className="space-y-3 text-[13.5px] text-[#2A303E]">
              <li className="flex items-start gap-2.5">
                <Check
                  className="mt-0.5 h-4 w-4 shrink-0 text-[#1F2433] stroke-[2.4]"
                  aria-hidden="true"
                />
                <span>Everything in Pro</span>
              </li>
              <li className="flex items-start gap-2.5">
                <Check
                  className="mt-0.5 h-4 w-4 shrink-0 text-[#1F2433] stroke-[2.4]"
                  aria-hidden="true"
                />
                <span>On-demand alerts</span>
              </li>
              {isResumeEnabled() && (
                <li className="flex items-start gap-2.5">
                  <Check
                    className="mt-0.5 h-4 w-4 shrink-0 text-[#1F2433] stroke-[2.4]"
                    aria-hidden="true"
                  />
                  <span className="leading-snug">
                    Resume fit insights{' '}
                    <span className="mt-0.5 inline-flex items-center rounded-full bg-[#EFEAFF] px-2 py-[1px] text-[10.5px] font-semibold text-[#5B45F5] align-middle whitespace-nowrap">
                      Coming soon
                    </span>
                  </span>
                </li>
              )}
            </ul>
          </div>

          <ComingSoonButton />
        </article>
      </div>

      {/* Back to previous step */}
      <div className="mt-6">
        <button
          type="button"
          onClick={onBack}
          className="inline-flex cursor-pointer items-center gap-2 rounded-lg py-1.5 pr-2 text-[13.5px] font-medium text-[#A39AB8] transition-colors duration-150 hover:text-white focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF]"
        >
          <ArrowLeft className="h-4 w-4" aria-hidden="true" />
          <span>Back to previous step</span>
        </button>
      </div>
    </div>
  );
}
