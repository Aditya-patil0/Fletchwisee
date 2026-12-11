import { Check } from 'lucide-react';
import { isResumeEnabled } from '../lib/features';
import { getDashboardStyles, type Theme } from '../lib/theme';
import type { PlanId } from './ChoosePlanStep';

interface DashboardPlanTabProps {
  theme: Theme;
  plan: PlanId;
}

// Shown only when resumes are switched on.
const RESUME_INSIGHTS = 'Resume fit insights';

// Must match the `plans` table and the onboarding plan step. See docs/frontend.md.
const PLANS: Array<{
  id: PlanId;
  name: string;
  price: string;
  period: string;
  tagline: string;
  features: string[];
}> = [
  {
    id: 'free',
    name: 'Free',
    price: '₹0',
    period: '/ forever',
    tagline: 'For casual job seekers',
    features: ['1 alert / day', '4 jobs per email', 'Email only'],
  },
  {
    id: 'pro',
    name: 'Pro',
    price: '₹200',
    period: '/ month',
    tagline: 'Best for active job hunters',
    features: ['3 alerts / day', 'All matching jobs', 'Email + WhatsApp + SMS'],
  },
  {
    id: 'premium',
    name: 'Premium',
    price: '₹1,000',
    period: '/ month',
    tagline: 'For maximum speed & insights',
    features: ['Everything in Pro', 'On-demand alerts', RESUME_INSIGHTS],
  },
];

/** Plan tab: the current plan, and the paid plans for information. Nothing can be bought yet. */
export function DashboardPlanTab({ theme, plan }: DashboardPlanTabProps) {
  const isLight = theme === 'light';
  const { panel, mutedText } = getDashboardStyles(theme);
  const isShown = (feature: string) => feature !== RESUME_INSIGHTS || isResumeEnabled();

  return (
    <div className="mx-auto flex w-full max-w-[1060px] flex-col gap-4">
      <div>
        <h1 className="text-[20px] font-extrabold tracking-[-0.02em]">Plan</h1>
        <p className={`mt-0.5 text-[12.5px] ${mutedText}`}>Paid plans are coming soon.</p>
      </div>

      <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
        {PLANS.map(({ id, name, price, period, tagline, features }) => {
          const isCurrent = plan === id;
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
                {features.filter(isShown).map((feature) => (
                  <li key={feature} className="flex items-center gap-2">
                    <Check aria-hidden="true" className="h-4 w-4 shrink-0 text-[#3B82F6]" />
                    {feature}
                  </li>
                ))}
              </ul>

              <p
                className={`rounded-[10px] py-2.5 text-center text-[13px] font-semibold ${
                  isCurrent
                    ? 'bg-[#2563EB] text-white'
                    : isLight
                      ? 'bg-[#EFEBFD] text-[#5E5878]'
                      : 'bg-white/10 text-[#B2A9C9]'
                }`}
              >
                {isCurrent ? 'Current plan' : 'Coming soon'}
              </p>
            </article>
          );
        })}
      </div>
    </div>
  );
}
