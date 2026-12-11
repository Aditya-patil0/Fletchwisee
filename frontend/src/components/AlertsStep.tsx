import React from 'react';
import { Check, Lock, Moon, Sun, Sunrise } from 'lucide-react';

export type AlertChannel = 'email' | 'whatsapp' | 'sms';
export type AlertSlot = 'morning' | 'afternoon' | 'evening';

export interface AlertsPreferencesData {
  channels: AlertChannel[];
  slots: AlertSlot[];
}

/** What the Free plan includes: one morning email a day. */
const FREE_PLAN_ALERTS: AlertsPreferencesData = {
  channels: ['email'],
  slots: ['morning'],
};

interface AlertsStepProps {
  userEmail: string;
  onBack: () => void;
  onFinish: (data: AlertsPreferencesData) => void;
}

const CHANNELS: Array<{ id: AlertChannel; label: string }> = [
  { id: 'email', label: 'Email' },
  { id: 'whatsapp', label: 'WhatsApp' },
  { id: 'sms', label: 'SMS' },
];

const SLOTS: Array<{
  id: AlertSlot;
  label: string;
  time: string;
  icon: React.ComponentType<{ className?: string }>;
}> = [
  { id: 'morning', label: 'Morning', time: '7:30 AM', icon: Sun },
  { id: 'afternoon', label: 'Afternoon', time: '1:30 PM', icon: Sunrise },
  { id: 'evening', label: 'Evening', time: '6:30 PM', icon: Moon },
];

/**
 * Onboarding step 5: how and when alerts arrive.
 * Only the Free plan exists, so its options are fixed and the paid ones are shown as coming soon.
 */
export function AlertsStep({ userEmail, onBack, onFinish }: AlertsStepProps) {
  const handleSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    onFinish(FREE_PLAN_ALERTS);
  };

  return (
    <div className="w-full text-left">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h2
            id="alerts-heading"
            className="text-[22px] sm:text-[25px] font-extrabold tracking-[-0.025em] text-[#111318]"
          >
            Where should we reach you?
          </h2>
          <p className="mt-1.5 text-[14px] text-[#646A7A]">
            Your Free plan includes one email every morning.
          </p>
        </div>

        <span className="shrink-0 rounded-full bg-[#F1F3F9] px-3 py-1 text-[11.5px] font-semibold text-[#51596B]">
          Free Plan
        </span>
      </div>

      <div className="mt-5 truncate rounded-[10px] border border-[#E6E9F2] bg-[#F8FAFC] px-4 py-3 text-[13px] text-[#4C5466]">
        <strong className="font-semibold text-[#1B1F2A]">Email:</strong> {userEmail}
      </div>

      <form onSubmit={handleSubmit} className="mt-6 space-y-6" noValidate>
        {/* Channels */}
        <div role="group" aria-labelledby="alert-channels-label">
          <div className="mb-2.5 flex items-center justify-between gap-2">
            <span id="alert-channels-label" className="text-[13.5px] font-semibold text-[#1B1F2A]">
              Alert me on
            </span>
            <span className="text-[12px] text-[#6B7284]">WhatsApp and SMS coming soon</span>
          </div>

          <div className="flex flex-wrap items-center gap-3">
            {CHANNELS.map(({ id, label }) => {
              const included = FREE_PLAN_ALERTS.channels.includes(id);
              return (
                <span
                  key={id}
                  role="checkbox"
                  aria-checked={included}
                  aria-disabled="true"
                  className={`inline-flex items-center gap-2.5 rounded-[9px] border px-3.5 py-2.5 text-[14px] font-medium ${
                    included
                      ? 'border-[#2563EB]/30 bg-[#F5F8FF] text-[#181C26]'
                      : 'border-[#E3E7F0] bg-[#F7F8FB] text-[#6B7284]'
                  }`}
                >
                  <span
                    aria-hidden="true"
                    className={`flex h-[18px] w-[18px] items-center justify-center rounded-[5px] ${
                      included
                        ? 'bg-[#2563EB] text-white'
                        : 'border border-[#D5DBE7] bg-[#EEF0F6] text-[#7D8496]'
                    }`}
                  >
                    {included ? (
                      <Check className="h-3 w-3 stroke-[3]" />
                    ) : (
                      <Lock className="h-2.5 w-2.5" />
                    )}
                  </span>
                  {label}
                </span>
              );
            })}
          </div>
        </div>

        {/* Times */}
        <div role="group" aria-labelledby="alert-times-label">
          <div className="mb-2.5 flex items-center justify-between gap-2">
            <span id="alert-times-label" className="text-[13.5px] font-semibold text-[#1B1F2A]">
              Alert time
            </span>
            <span className="text-[12px] text-[#6B7284]">More times coming soon</span>
          </div>

          <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-3">
            {SLOTS.map(({ id, label, time, icon: Icon }) => {
              const included = FREE_PLAN_ALERTS.slots.includes(id);
              return (
                <span
                  key={id}
                  role="checkbox"
                  aria-checked={included}
                  aria-disabled="true"
                  className={`flex h-[46px] items-center justify-between gap-2 rounded-[10px] border px-3 text-[13.5px] whitespace-nowrap ${
                    included
                      ? 'border-[#2563EB] bg-[#F5F8FF] font-semibold text-[#14171F] shadow-[0_2px_8px_rgba(37,99,235,0.12)]'
                      : 'border-[#E3E7F0] bg-[#F7F8FB] font-medium text-[#6B7284]'
                  }`}
                >
                  <span className="flex items-center gap-2">
                    <Icon
                      className={`h-4 w-4 shrink-0 ${included ? 'text-[#F59E0B]' : 'text-[#A2A8B8]'}`}
                    />
                    {label}
                  </span>
                  <span
                    className={`rounded-[6px] px-1.5 py-0.5 text-[12px] font-semibold tabular-nums ${
                      included ? 'bg-[#E1ECFF] text-[#1D4ED8]' : 'bg-[#EAEDF5] text-[#6B7284]'
                    }`}
                  >
                    {time}
                  </span>
                </span>
              );
            })}
          </div>
        </div>

        <div className="flex items-center justify-between gap-4 border-t border-[#ECEEF4] pt-5">
          <button
            type="button"
            onClick={onBack}
            className="inline-flex h-[42px] cursor-pointer items-center justify-center rounded-[9px] px-4 text-[14px] font-semibold text-[#555C6E] transition-colors duration-150 hover:bg-[#F3F4F8] hover:text-[#111318] active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#5B45F5]"
          >
            Back
          </button>

          <button
            type="submit"
            className="inline-flex h-[42px] min-w-[132px] cursor-pointer items-center justify-center rounded-[9px] bg-[#2563EB] px-6 text-[14px] font-semibold text-white shadow-[0_3px_12px_rgba(37,99,235,0.34)] transition-all duration-150 hover:bg-[#1D4ED8] active:scale-[0.98] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#2563EB] focus-visible:ring-offset-2 whitespace-nowrap"
          >
            Finish setup
          </button>
        </div>
      </form>
    </div>
  );
}
