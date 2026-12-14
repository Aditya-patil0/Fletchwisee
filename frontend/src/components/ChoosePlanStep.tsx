import { ArrowLeft, Check } from 'lucide-react';
import { getPlanFeatures, usePlans, type Plan } from '../data/plans';

export type PlanId = 'free' | 'pro' | 'premium';

interface ChoosePlanStepProps {
  firstName: string;
  /** The choice made in this onboarding, or null before one is made. */
  selectedPlan: PlanId | null;
  /** Paid plans that can be bought now. A paid plan missing here cannot be chosen. */
  availablePlans: string[];
  onSelectPlan: (plan: PlanId) => void;
  onBack: () => void;
}

/**
 * Chooses a paid plan. The payment comes after the last onboarding step, so this only records the choice.
 * Switched off, with the reason, while payments are not set up for that plan.
 */
function ChoosePaidButton({
  plan,
  available,
  selected,
  onSelect,
}: {
  plan: Plan;
  available: boolean;
  selected: boolean;
  onSelect: () => void;
}) {
  if (!available) {
    return (
      <button
        type="button"
        disabled
        className="mt-7 flex h-[44px] w-full cursor-not-allowed items-center justify-center rounded-[10px] border border-[#E2E6EF] bg-[#F3F4F8] px-4 text-[14px] font-semibold text-[#5F6678] whitespace-nowrap"
      >
        Not available yet
      </button>
    );
  }
  return (
    <button
      type="button"
      onClick={onSelect}
      className={`mt-7 flex h-[44px] w-full cursor-pointer items-center justify-center gap-2 rounded-[10px] border px-4 text-[14px] font-semibold transition-all duration-150 active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#5B45F5] focus-visible:ring-offset-2 whitespace-nowrap ${
        selected
          ? 'border-[#2563EB] bg-[#EFF4FF] text-[#1D4ED8]'
          : 'border-[#2563EB] bg-[#2563EB] text-white hover:bg-[#1D4ED8]'
      }`}
    >
      {selected ? (
        <>
          <Check className="h-4 w-4 stroke-[2.5]" aria-hidden="true" />
          <span>Selected {plan.name}</span>
        </>
      ) : (
        `Choose ${plan.name}`
      )}
    </button>
  );
}

/** Price, tagline and features of one plan. */
function PlanSummary({ plan, checkClass }: { plan: Plan; checkClass: string }) {
  return (
    <>
      <div className="mt-2 flex items-baseline gap-1.5">
        <span className="text-[34px] font-extrabold leading-none tracking-[-0.03em] tabular-nums text-[#111318]">
          {plan.price}
        </span>
        <span className="text-[14px] font-normal text-[#7B8294]">{plan.period}</span>
      </div>

      <p className="mt-2.5 text-[13.5px] text-[#646A7A]">{plan.tagline}</p>

      <div className="my-5 h-px w-full bg-[#ECEEF4]" />

      <ul className="space-y-3 text-[13.5px] text-[#2A303E]">
        {getPlanFeatures(plan).map(({ label, comingSoon }) => (
          <li key={label} className="flex items-start gap-2.5">
            <Check
              className={`mt-0.5 h-4 w-4 shrink-0 stroke-[2.4] ${checkClass}`}
              aria-hidden="true"
            />
            <span className="leading-snug">
              {label}
              {comingSoon && (
                <>
                  {' '}
                  <span className="mt-0.5 inline-flex items-center rounded-full bg-[#EFEAFF] px-2 py-[1px] text-[10.5px] font-semibold text-[#5B45F5] align-middle whitespace-nowrap">
                    Coming soon
                  </span>
                </>
              )}
            </span>
          </li>
        ))}
      </ul>
    </>
  );
}

/**
 * Onboarding step 4: plan choice. Free starts at once; Pro and Premium are paid for after the last step, so until
 * the payment goes through the user is on Free.
 */
export function ChoosePlanStep({
  firstName,
  selectedPlan,
  availablePlans,
  onSelectPlan,
  onBack,
}: ChoosePlanStepProps) {
  const plans = usePlans();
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
          Start free, or choose Pro or Premium and pay after the last step. You can change plans
          from your dashboard later.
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

            <PlanSummary plan={plans.free} checkClass="text-[#22A055]" />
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
        <article
          className={`flex flex-col justify-between rounded-[16px] bg-white p-6 text-[#14171F] shadow-[0_0_32px_rgba(37,99,235,0.46),0_22px_52px_-14px_rgba(6,2,18,0.68)] sm:p-7 ${
            selectedPlan === 'pro' ? 'ring-4 ring-[#2563EB]' : 'ring-2 ring-[#2563EB]'
          }`}
        >
          <div>
            <div className="flex min-h-[26px] items-center justify-between gap-2">
              <h3 className="text-[17px] font-bold text-[#14171F]">Pro</h3>
              <span className="inline-flex shrink-0 items-center rounded-full bg-[#F97316] px-2.5 py-[3px] text-[11px] font-semibold text-white whitespace-nowrap">
                Most popular
              </span>
            </div>

            <PlanSummary plan={plans.pro} checkClass="text-[#2563EB]" />
          </div>

          <ChoosePaidButton
            plan={plans.pro}
            available={availablePlans.includes('pro')}
            selected={selectedPlan === 'pro'}
            onSelect={() => onSelectPlan('pro')}
          />
        </article>

        {/* 3. PREMIUM PLAN */}
        <article
          className={`flex flex-col justify-between rounded-[16px] bg-white p-6 text-[#14171F] shadow-[0_20px_50px_-14px_rgba(6,2,18,0.62)] sm:p-7 ${
            selectedPlan === 'premium' ? 'ring-2 ring-[#5B45F5]' : ''
          }`}
        >
          <div>
            <div className="flex min-h-[26px] items-center justify-between gap-2">
              <h3 className="text-[17px] font-bold text-[#14171F]">Premium</h3>
            </div>

            <PlanSummary plan={plans.premium} checkClass="text-[#1F2433]" />
          </div>

          <ChoosePaidButton
            plan={plans.premium}
            available={availablePlans.includes('premium')}
            selected={selectedPlan === 'premium'}
            onSelect={() => onSelectPlan('premium')}
          />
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
