import React from 'react';
import { motion } from 'motion/react';
import {
  Bell,
  Briefcase,
  Check,
  CheckCircle2,
  CreditCard,
  Lock,
  Settings,
  User,
} from 'lucide-react';

interface OnboardingStep {
  id: string;
  label: string;
  icon: React.ComponentType<{ className?: string }>;
}

const ONBOARDING_STEPS: OnboardingStep[] = [
  { id: 'personal', label: 'Personal details', icon: User },
  { id: 'preferences', label: 'Job preferences', icon: Briefcase },
  { id: 'skills', label: 'Skills & companies', icon: Settings },
  { id: 'plan', label: 'Choose plan', icon: CreditCard },
  { id: 'alerts', label: 'Alerts', icon: Bell },
  { id: 'done', label: 'All set', icon: CheckCircle2 },
];

interface OnboardingSidebarProps {
  activeStepIndex: number;
  maxCompletedIndex: number;
  maxImplementedIndex: number;
  activeSubLabel?: string | null;
  firstName: string;
  onSelectStep: (index: number) => void;
  onSignOut: () => void;
}

/**
 * Onboarding progress: a horizontal bar on small screens, a vertical list on large ones.
 * A step can be clicked once the one before it is complete and the step itself is built.
 */
export function OnboardingSidebar({
  activeStepIndex,
  maxCompletedIndex,
  maxImplementedIndex,
  activeSubLabel,
  firstName,
  onSelectStep,
  onSignOut,
}: OnboardingSidebarProps) {
  const greetingName = firstName.trim() || 'there';
  const activeStep = ONBOARDING_STEPS[activeStepIndex] ?? ONBOARDING_STEPS[0];
  const isAllComplete = activeStepIndex === ONBOARDING_STEPS.length - 1;

  const isStepClickable = (index: number) =>
    index <= Math.min(maxCompletedIndex + 1, maxImplementedIndex);

  return (
    <div className="flex flex-1 flex-col justify-between pt-5 lg:pt-10">
      {/* Compact Horizontal Progress Bar for Mobile & Tablet (< lg) */}
      <div className="lg:hidden">
        <div className="flex items-center justify-between gap-3">
          <div className="flex min-w-0 items-center gap-2">
            <span className="truncate text-[14px] font-semibold text-white">
              {activeStep.label}
            </span>
            {isAllComplete ? (
              <span className="shrink-0 rounded-full border border-[#22B567]/45 bg-[#123326] px-2 py-[1px] text-[10.5px] font-semibold text-[#6EE7A7]">
                Complete
              </span>
            ) : (
              <span className="shrink-0 rounded-full border border-[#724B24]/55 bg-[#382519] px-2 py-[1px] text-[10.5px] font-semibold text-[#F1A34C]">
                Active
              </span>
            )}
          </div>
          <div className="flex shrink-0 items-center gap-3">
            <span className="text-[13px] font-semibold text-[#D6CFE8]">Hi {greetingName}</span>
            <button
              type="button"
              onClick={onSignOut}
              className="cursor-pointer text-[11.5px] font-medium text-[#8B82A3] transition-colors hover:text-white"
            >
              Switch
            </button>
          </div>
        </div>

        {/* 6 Horizontal Step Nodes */}
        <ol
          aria-label="Profile setup progress"
          className="mt-4 flex items-center justify-between gap-1"
        >
          {ONBOARDING_STEPS.map((step, index) => {
            const Icon = step.icon;
            const isActive = index === activeStepIndex && !isAllComplete;
            const isCompleted = isAllComplete || index < activeStepIndex || index <= maxCompletedIndex;
            const canClick = isStepClickable(index);
            const isLast = index === ONBOARDING_STEPS.length - 1;

            return (
              <li key={step.id} className="flex flex-1 items-center last:flex-none">
                <button
                  type="button"
                  disabled={!canClick}
                  onClick={() => canClick && onSelectStep(index)}
                  title={step.label}
                  aria-label={step.label}
                  className={`relative flex h-[32px] w-[32px] shrink-0 items-center justify-center rounded-full transition-all duration-150 ${
                    canClick ? 'cursor-pointer' : 'cursor-default'
                  } ${
                    isActive
                      ? 'bg-gradient-to-br from-[#5B6CFF] to-[#4540E6] text-white shadow-[0_0_16px_rgba(91,108,255,0.6)] ring-2 ring-[#7C8BFF]/35'
                      : isCompleted
                        ? 'bg-[#22B567] text-white shadow-[0_0_12px_rgba(34,181,103,0.38)]'
                        : 'border border-white/[0.08] bg-white/[0.06] text-[#7D7496]'
                  }`}
                >
                  {isCompleted && !isActive ? (
                    <Check className="h-3.5 w-3.5 stroke-[2.6]" />
                  ) : (
                    <Icon className="h-[14px] w-[14px]" />
                  )}
                </button>
                {!isLast && (
                  <span
                    aria-hidden="true"
                    className={`mx-1 h-[1.5px] flex-1 rounded-full transition-colors duration-200 ${
                      isAllComplete || index < activeStepIndex
                        ? 'bg-[#22B567]/80'
                        : 'bg-white/[0.12]'
                    }`}
                  />
                )}
              </li>
            );
          })}
        </ol>
      </div>

      {/* Persistent 6-Step Vertical Progress Rail for Desktop (lg+) */}
      <nav aria-label="Profile setup progress" className="hidden py-2 lg:block">
        <ol className="relative flex flex-col">
          {ONBOARDING_STEPS.map((step, index) => {
            const Icon = step.icon;
            const isActive = index === activeStepIndex && !isAllComplete;
            const isCompleted =
              isAllComplete || (!isActive && (index < activeStepIndex || index <= maxCompletedIndex));
            const canClick = isStepClickable(index);
            const isLast = index === ONBOARDING_STEPS.length - 1;

            return (
              <li key={step.id} className="relative flex items-start gap-3.5 pb-7 last:pb-0">
                {/* Vertical connector line */}
                {!isLast && (
                  <span
                    aria-hidden="true"
                    className={`absolute left-[18px] top-[38px] bottom-0 w-[1.5px] transition-colors duration-200 ${
                      isAllComplete
                        ? 'bg-[#22B567]/70'
                        : index < activeStepIndex
                          ? 'bg-gradient-to-b from-[#22B567]/80 to-[#6B5BFF]/65'
                          : isActive
                            ? 'bg-gradient-to-b from-[#6B5BFF] via-[#6B5BFF]/38 to-white/[0.12]'
                            : 'bg-white/[0.11]'
                    }`}
                  />
                )}

                {/* Step icon node */}
                <button
                  type="button"
                  disabled={!canClick}
                  onClick={() => canClick && onSelectStep(index)}
                  className={`relative z-10 flex h-[37px] w-[37px] shrink-0 items-center justify-center rounded-full transition-colors duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] ${
                    canClick ? 'cursor-pointer' : 'cursor-default'
                  } ${
                    isActive
                      ? 'text-white'
                      : isCompleted
                        ? 'bg-[#22B567] text-white shadow-[0_0_14px_rgba(34,181,103,0.38)] hover:bg-[#1EA35C]'
                        : 'border border-white/[0.08] bg-white/[0.06] text-[#7D7496]'
                  }`}
                >
                  {isActive && (
                    <motion.span
                      layoutId="active-step-halo"
                      transition={{ type: 'spring', stiffness: 520, damping: 36 }}
                      className="absolute inset-0 rounded-full bg-gradient-to-br from-[#6370FF] to-[#4A42E8] shadow-[0_0_22px_rgba(99,112,255,0.62)] ring-2 ring-[#828EFF]/35"
                    />
                  )}
                  <span className="relative z-10 flex items-center justify-center">
                    {isCompleted ? (
                      <Check className="h-[16px] w-[16px] stroke-[2.6]" />
                    ) : (
                      <Icon className="h-[17px] w-[17px]" />
                    )}
                  </span>
                </button>

                {/* Step label & Active pill */}
                <button
                  type="button"
                  disabled={!canClick}
                  onClick={() => canClick && onSelectStep(index)}
                  className={`min-w-0 pt-1.5 text-left ${
                    canClick ? 'cursor-pointer' : 'cursor-default'
                  }`}
                >
                  <p
                    className={`text-[14px] leading-tight transition-colors duration-150 ${
                      isActive
                        ? 'font-semibold text-white'
                        : isAllComplete
                          ? 'font-medium text-[#D6D2E3] hover:text-white'
                          : isCompleted
                            ? 'font-medium text-[#7FE0AA] hover:text-[#A3ECC2]'
                            : 'font-medium text-[#8B82A3]'
                    }`}
                  >
                    {step.label}
                  </p>
                  {isActive && (
                    <div className="mt-1.5 flex flex-col items-start gap-1.5">
                      <motion.span
                        layoutId="active-step-pill"
                        transition={{ type: 'spring', stiffness: 520, damping: 36 }}
                        className="inline-flex items-center rounded-full border border-[#724B24]/55 bg-[#382519] px-2.5 py-[2px] text-[10.5px] font-semibold tracking-[0.01em] text-[#F1A34C]"
                      >
                        Active
                      </motion.span>
                      {activeSubLabel && (
                        <span className="inline-flex items-center gap-1.5 text-[11.5px] font-medium text-[#E5A75C]">
                          <Lock className="h-3 w-3 shrink-0" aria-hidden="true" />
                          <span>{activeSubLabel}</span>
                        </span>
                      )}
                    </div>
                  )}
                </button>
              </li>
            );
          })}
        </ol>
      </nav>

      {/* Bottom Corner Personalized Greeting (Desktop) */}
      <div className="mt-8 hidden pt-4 lg:block">
        <p className="text-[16px] font-bold tracking-[-0.015em] text-white">
          Hi {greetingName}
        </p>
        <p className="mt-1.5 max-w-[230px] text-[12.5px] leading-[1.48] text-[#837A97]">
          {isAllComplete
            ? 'Setup complete! Your profile is ready.'
            : "Let's set up your profile, it takes under 2 minutes"}
        </p>
        <button
          type="button"
          onClick={onSignOut}
          className="mt-3 cursor-pointer text-[11.5px] font-medium text-[#6C6382] transition-colors hover:text-[#BEB5D6] focus-visible:outline-none focus-visible:text-white focus-visible:underline"
        >
          Switch account
        </button>
      </div>
    </div>
  );
}
