import { motion } from 'motion/react';
import { ArrowRight } from 'lucide-react';
import type { PlanId } from './ChoosePlanStep';
import type { WorkMode } from './JobPreferencesStep';
import type { AlertSlot } from './AlertsStep';

interface AllSetStepProps {
  firstName: string;
  primaryRole: string;
  workModes: WorkMode[];
  preferredLocations: string[];
  currentCity: string;
  plan: PlanId;
  alertSlots: AlertSlot[];
  /** Plays the looping check mark, stars and arrow animations. */
  celebrating: boolean;
  /** A paid plan chosen in onboarding: the button leads to its payment page instead of the dashboard. */
  paidChoice?: PlanId | null;
  onOpenDashboard: () => void;
}

function getShortRoleLabel(role: string): string {
  return role
    .replace(/\s+Developer$/i, '')
    .replace(/\s+Engineer$/i, '')
    .trim() || 'Software';
}

function getFirstAlertTimeLabel(slots: AlertSlot[]): string {
  if (slots.includes('morning')) return '7:30 AM';
  if (slots.includes('afternoon')) return '1:30 PM';
  if (slots.includes('evening')) return '6:30 PM';
  return '7:30 AM';
}

/** Onboarding step 6: confirms setup and sums up the main choices. */
export function AllSetStep({
  firstName,
  primaryRole,
  workModes,
  preferredLocations,
  currentCity,
  plan,
  alertSlots,
  celebrating,
  paidChoice = null,
  onOpenDashboard,
}: AllSetStepProps) {
  const cleanName = firstName.trim() || 'there';
  const roleChip = getShortRoleLabel(primaryRole);
  const workModeChip = workModes.length > 0 ? workModes.join(', ') : 'Hybrid';

  const hasOfficeMode = workModes.includes('Hybrid') || workModes.includes('Onsite');
  const locationChip = hasOfficeMode
    ? preferredLocations.length > 0
      ? preferredLocations.map((loc) => loc.split(',')[0].trim()).join(', ')
      : currentCity.split(',')[0].trim() || 'India'
    : 'Remote anywhere';

  const firstAlertTime = getFirstAlertTimeLabel(alertSlots);

  const planBadge =
    plan === 'pro'
      ? { label: 'Pro', className: 'bg-[#F97316] text-white' }
      : plan === 'premium'
        ? { label: 'Premium', className: 'bg-[#5B45F5] text-white' }
        : { label: 'Free', className: 'bg-[#1E293B] text-white' };

  return (
    <div className="w-full py-2 text-center sm:py-4">
      {/* Continuous Celebratory Checkmark + Orbiting Arrow Hero Emblem */}
      <div className="relative mx-auto flex h-[132px] w-[184px] items-center justify-center select-none">
        {/* Continuous expanding celebration pulse rings behind green check */}
        {celebrating && (
          <>
            <motion.span
              aria-hidden="true"
              className="absolute h-[84px] w-[84px] rounded-full border-2 border-[#34D399]/55"
              initial={{ scale: 0.9, opacity: 0.7 }}
              animate={{ scale: [0.95, 1.55], opacity: [0.6, 0] }}
              transition={{ duration: 1.9, repeat: Infinity, ease: 'easeOut' }}
            />
            <motion.span
              aria-hidden="true"
              className="absolute h-[84px] w-[84px] rounded-full border border-[#8B6BFF]/50"
              initial={{ scale: 0.95, opacity: 0.6 }}
              animate={{ scale: [1, 1.72], opacity: [0.5, 0] }}
              transition={{ duration: 1.9, delay: 0.85, repeat: Infinity, ease: 'easeOut' }}
            />
          </>
        )}

        {/* Twinkling celebration stars */}
        <motion.svg
          aria-hidden="true"
          viewBox="0 0 18 18"
          className="absolute top-2.5 right-[58px] h-[14px] w-[14px] text-[#9A7BFF]"
          animate={
            celebrating
              ? { scale: [0.7, 1.25, 0.7], opacity: [0.45, 1, 0.45], rotate: [0, 20, 0] }
              : { scale: 1, opacity: 0.75 }
          }
          transition={{ duration: 1.6, repeat: celebrating ? Infinity : 0, ease: 'easeInOut' }}
        >
          <path
            d="M9 1L10.8 7.2L17 9L10.8 10.8L9 17L7.2 10.8L1 9L7.2 7.2L9 1Z"
            fill="currentColor"
          />
        </motion.svg>

        <motion.svg
          aria-hidden="true"
          viewBox="0 0 18 18"
          className="absolute bottom-5 right-[38px] h-[13px] w-[13px] text-[#7B61FF]"
          animate={
            celebrating
              ? { scale: [0.65, 1.2, 0.65], opacity: [0.4, 1, 0.4], rotate: [0, -18, 0] }
              : { scale: 1, opacity: 0.7 }
          }
          transition={{
            duration: 1.8,
            delay: 0.55,
            repeat: celebrating ? Infinity : 0,
            ease: 'easeInOut',
          }}
        >
          <path
            d="M9 1L10.8 7.2L17 9L10.8 10.8L9 17L7.2 10.8L1 9L7.2 7.2L9 1Z"
            fill="currentColor"
          />
        </motion.svg>

        <motion.svg
          aria-hidden="true"
          viewBox="0 0 18 18"
          className="absolute top-10 left-[30px] h-[10px] w-[10px] text-[#A78BFA]"
          animate={
            celebrating
              ? { scale: [0.6, 1.2, 0.6], opacity: [0.35, 0.95, 0.35] }
              : { scale: 1, opacity: 0.6 }
          }
          transition={{
            duration: 1.7,
            delay: 0.3,
            repeat: celebrating ? Infinity : 0,
            ease: 'easeInOut',
          }}
        >
          <path
            d="M9 1L10.8 7.2L17 9L10.8 10.8L9 17L7.2 10.8L1 9L7.2 7.2L9 1Z"
            fill="currentColor"
          />
        </motion.svg>

        {/* Central Green Checkmark Medallion with rhythmic triumphant pulse */}
        <motion.div
          animate={
            celebrating
              ? { scale: [1, 1.07, 1, 1.03, 1] }
              : { scale: 1 }
          }
          transition={{
            duration: 2.2,
            repeat: celebrating ? Infinity : 0,
            ease: 'easeInOut',
          }}
          className="relative z-10 flex h-[86px] w-[86px] items-center justify-center rounded-full bg-gradient-to-br from-[#3CD07E] via-[#2BC06D] to-[#1FA65B] shadow-[0_14px_30px_-8px_rgba(34,185,101,0.55)]"
        >
          <svg
            viewBox="0 0 48 48"
            fill="none"
            className="h-[46px] w-[46px]"
            aria-hidden="true"
          >
            <motion.path
              d="M12.5 25.2L20.5 33.2L36 16.2"
              stroke="#FFFFFF"
              strokeWidth="5"
              strokeLinecap="round"
              strokeLinejoin="round"
              initial={{ pathLength: 0 }}
              animate={
                celebrating
                  ? { pathLength: [1, 1, 0, 1, 1] }
                  : { pathLength: 1 }
              }
              transition={{
                duration: 2.8,
                times: [0, 0.62, 0.68, 0.86, 1],
                repeat: celebrating ? Infinity : 0,
                ease: 'easeInOut',
              }}
            />
          </svg>
        </motion.div>

        {/* Luminous Orbital Swoosh Arc sweeping across the badge */}
        <svg
          viewBox="0 0 184 132"
          fill="none"
          className="pointer-events-none absolute inset-0 z-20 h-full w-full"
          aria-hidden="true"
        >
          <defs>
            <linearGradient id="swoosh-grad" x1="22" y1="110" x2="152" y2="28" gradientUnits="userSpaceOnUse">
              <stop offset="0%" stopColor="#8B7AFF" stopOpacity="0.15" />
              <stop offset="48%" stopColor="#9D8BFF" stopOpacity="0.78" />
              <stop offset="100%" stopColor="#6D52FF" stopOpacity="0.95" />
            </linearGradient>
          </defs>
          <motion.path
            d="M36 96C26 112 52 114 96 86C125 68 144 48 153 34"
            stroke="url(#swoosh-grad)"
            strokeWidth="3.2"
            strokeLinecap="round"
            initial={{ pathLength: 0, opacity: 0 }}
            animate={
              celebrating
                ? {
                    pathLength: [0, 1, 1, 0],
                    opacity: [0, 1, 0.9, 0],
                  }
                : { pathLength: 1, opacity: 0.85 }
            }
            transition={{
              duration: 2.2,
              times: [0, 0.45, 0.8, 1],
              repeat: celebrating ? Infinity : 0,
              ease: [0.22, 1, 0.36, 1],
            }}
          />
        </svg>

        {/* Continuous Looping Fletchwisee Paper-Plane Arrow swooping in & launching */}
        <motion.div
          aria-hidden="true"
          className="pointer-events-none absolute z-30 drop-shadow-[0_0_14px_rgba(124,92,255,0.65)]"
          initial={{ x: -34, y: 24, scale: 0.6, opacity: 0, rotate: -14 }}
          animate={
            celebrating
              ? {
                  x: [-36, 18, 52, 58, 72],
                  y: [26, -6, -32, -36, -46],
                  scale: [0.55, 0.95, 1.08, 1.05, 0.72],
                  opacity: [0, 0.95, 1, 1, 0],
                  rotate: [-16, -4, 0, 2, 8],
                }
              : { x: 52, y: -32, scale: 1, opacity: 1, rotate: 0 }
          }
          transition={{
            duration: 2.2,
            times: [0, 0.32, 0.56, 0.82, 1],
            repeat: celebrating ? Infinity : 0,
            ease: [0.22, 1, 0.36, 1],
          }}
        >
          <svg viewBox="0 0 40 40" fill="none" className="h-[42px] w-[42px]">
            <defs>
              <linearGradient id="celebrate-arrow-stroke" x1="5" y1="34" x2="35" y2="6" gradientUnits="userSpaceOnUse">
                <stop offset="0%" stopColor="#5D6BFF" />
                <stop offset="100%" stopColor="#8A6CFF" />
              </linearGradient>
              <linearGradient id="celebrate-arrow-fill" x1="8" y1="24" x2="34" y2="8" gradientUnits="userSpaceOnUse">
                <stop offset="0%" stopColor="#C4B5FD" stopOpacity="0.65" />
                <stop offset="100%" stopColor="#EDE9FE" stopOpacity="0.92" />
              </linearGradient>
            </defs>
            <path
              d="M34.2 6.8L6.8 17.1C5.9 17.4 5.9 18.7 6.8 19.1L17 23.3L21.2 33.5C21.6 34.4 22.9 34.4 23.2 33.5L33.5 6.1C33.8 5.6 34.5 6.3 34.2 6.8Z"
              fill="url(#celebrate-arrow-fill)"
              stroke="url(#celebrate-arrow-stroke)"
              strokeWidth="2.4"
              strokeLinejoin="round"
            />
            <path
              d="M33.2 7.2L17 23.3"
              stroke="url(#celebrate-arrow-stroke)"
              strokeWidth="2.2"
              strokeLinecap="round"
            />
          </svg>
        </motion.div>
      </div>

      {/* Headline */}
      <h2
        id="all-set-heading"
        className="mt-3 inline-flex flex-wrap items-center justify-center gap-2 text-[25px] sm:text-[29px] font-extrabold tracking-[-0.028em] text-[#111318]"
      >
        <span>You&apos;re all set, {cleanName}!</span>
        <motion.span
          role="img"
          aria-label="Celebration"
          className="inline-block origin-bottom-left"
          animate={
            celebrating
              ? { rotate: [0, -10, 14, -6, 0], scale: [1, 1.12, 1] }
              : { rotate: 0, scale: 1 }
          }
          transition={{ duration: 1.8, repeat: celebrating ? Infinity : 0, ease: 'easeInOut' }}
        >
          🎉
        </motion.span>
      </h2>

      {/* Subtitle */}
      <p className="mt-2 text-[14.5px] font-normal text-[#606778]">
        Your first alert lands tomorrow at {firstAlertTime}
      </p>

      {/* Dynamic User Profile Summary Chips */}
      <div className="mt-6 flex flex-wrap items-center justify-center gap-2">
        <span className="inline-flex items-center rounded-full bg-[#EDF0F7] px-3.5 py-1.5 text-[13px] font-semibold text-[#2A3244]">
          {roleChip}
        </span>
        <span className="inline-flex items-center rounded-full bg-[#EDF0F7] px-3.5 py-1.5 text-[13px] font-semibold text-[#2A3244]">
          {workModeChip}
        </span>
        <span className="inline-flex items-center rounded-full bg-[#EDF0F7] px-3.5 py-1.5 text-[13px] font-semibold text-[#2A3244]">
          {locationChip}
        </span>
        <span
          className={`inline-flex items-center rounded-full px-3.5 py-1.5 text-[13px] font-bold ${planBadge.className}`}
        >
          {planBadge.label}
        </span>
      </div>

      {/* Primary CTA: Open my dashboard */}
      <div className="mt-7 flex justify-center">
        <button
          type="button"
          onClick={onOpenDashboard}
          className="group inline-flex h-[46px] cursor-pointer items-center justify-center gap-2 rounded-[10px] bg-[#2563EB] px-7 text-[14.5px] font-semibold text-white shadow-[0_6px_20px_rgba(37,99,235,0.38)] transition-all duration-150 hover:bg-[#1D4ED8] active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#2563EB] focus-visible:ring-offset-2 whitespace-nowrap"
        >
          <span>
            {paidChoice
              ? `Continue to pay for ${paidChoice === 'pro' ? 'Pro' : 'Premium'}`
              : 'Open my dashboard'}
          </span>
          <motion.span
            aria-hidden="true"
            className="inline-flex items-center"
            animate={celebrating ? { x: [0, 4, 0] } : { x: 0 }}
            transition={{ duration: 1.3, repeat: celebrating ? Infinity : 0, ease: 'easeInOut' }}
          >
            <ArrowRight className="h-4 w-4" />
          </motion.span>
        </button>
      </div>

      {paidChoice && (
        <p className="mt-3 text-[12.5px] text-[#9B92B2]">
          You get Free alerts until the payment goes through. You can also pay later from the Plan
          tab.
        </p>
      )}

      {/* Footer Settings Note */}
      <p className="mt-5 text-[13px] text-[#7A8193]">
        You can update your preferences or alerts anytime in settings.
      </p>
    </div>
  );
}
