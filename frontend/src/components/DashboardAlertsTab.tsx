import { useState } from 'react';
import { Check, Clock, Loader2, Lock, Send, Zap } from 'lucide-react';
import type { RecentAlert } from '../api/dashboard';
import { ALERT_CHANNELS, ALERT_SLOTS, FREE_PLAN_ALERTS } from '../data/alertOptions';
import type { AlertSlot } from './AlertsStep';
import { getDashboardStyles, type Theme } from '../lib/theme';

interface DashboardAlertsTabProps {
  theme: Theme;
  email: string;
  enabled: boolean;
  /** True if the alerts are off because the user unsubscribed from an email. */
  unsubscribed?: boolean;
  /** Emails that were sent, newest first. */
  recentAlerts: RecentAlert[];
  /** True while an on-demand email was asked for and is not sent yet. */
  onDemandPending?: boolean;
  onEnabledChange: (enabled: boolean) => void;
  /** The alert times that are switched on. */
  slots: AlertSlot[];
  /** How many times a day the plan allows. With one, the time is fixed to the morning. */
  maxSlots: number;
  /** True while a change is being saved. */
  isSaving: boolean;
  /** Saves new alert times, earliest first. */
  onSlotsChange: (slots: AlertSlot[]) => void;
  /** True on a plan with on-demand alerts (Premium). */
  onDemand: boolean;
  /** Asks for an email with the new jobs now. */
  onSendNow: () => Promise<void>;
}

const formatSentAt = (date: string) =>
  new Date(date).toLocaleString('en-IN', {
    day: 'numeric',
    month: 'short',
    hour: 'numeric',
    minute: '2-digit',
  });

/**
 * Alerts tab: pause or resume alerts, choose the alert times the plan allows, and see the recent emails.
 * Email is the only channel. Free has one time, the morning; a paid plan chooses up to its number of times.
 */
export function DashboardAlertsTab({
  theme,
  email,
  enabled,
  unsubscribed = false,
  recentAlerts,
  onDemandPending = false,
  onEnabledChange,
  slots,
  maxSlots,
  isSaving,
  onSlotsChange,
  onDemand,
  onSendNow,
}: DashboardAlertsTabProps) {
  const canChoose = maxSlots > 1;
  const [isSending, setIsSending] = useState(false);

  const sendNow = async () => {
    setIsSending(true);
    try {
      await onSendNow();
    } finally {
      setIsSending(false);
    }
  };

  const toggleSlot = (slot: AlertSlot) => {
    const next = slots.includes(slot) ? slots.filter((s) => s !== slot) : [...slots, slot];
    onSlotsChange(ALERT_SLOTS.map(({ id }) => id).filter((id) => next.includes(id)));
  };

  const renderTime = (id: AlertSlot, label: string, time: string) => {
    const isOn = slots.includes(id);
    // The last time cannot be switched off (pause alerts instead), and no more than the plan allows on.
    const isLocked = isSaving || (isOn ? slots.length === 1 : slots.length >= maxSlots);
    return (
      <button
        key={id}
        type="button"
        role="checkbox"
        aria-checked={isOn}
        disabled={isLocked}
        onClick={() => toggleSlot(id)}
        className={`flex min-h-11 items-center justify-between gap-2 rounded-[10px] border px-3 py-2 text-left text-[13px] font-semibold enabled:cursor-pointer disabled:opacity-70 ${
          isOn
            ? 'border-[#8B5CF6] bg-[#7C5CFF]/[0.16]'
            : isLight
              ? 'border-[#E6E2F6] bg-white text-[#1F2433] enabled:hover:border-[#8B5CF6]'
              : 'border-white/10 bg-white/[0.04] enabled:hover:border-[#A78BFA]'
        }`}
      >
        <span>
          {label}
          <span className="block text-[12px] font-medium tabular-nums">{time}</span>
        </span>
        {isOn && <Check aria-hidden="true" className="h-4 w-4 text-[#A78BFA]" />}
      </button>
    );
  };
  const isLight = theme === 'light';
  const { panel, mutedText } = getDashboardStyles(theme);
  const lastOnDemand = recentAlerts.find((alert) => alert.slot === 'on_demand');
  const usedToday =
    onDemandPending || (!!lastOnDemand && new Date(lastOnDemand.sentAt).toDateString() === new Date().toDateString());
  // The step that is under way: 0 before asking, 1 while the jobs are found, 3 once today's email went out.
  let onDemandStep = 0;
  if (onDemandPending) onDemandStep = 1;
  else if (usedToday) onDemandStep = 3;

  const renderOption = (id: string, label: string, included: boolean, detail?: string) => {
    const lockedClass = isLight
      ? 'border-[#E6E2F6] bg-[#F7F5FD] text-[#6B6488]'
      : 'border-white/[0.06] bg-white/[0.03] text-[#9A91B4]';
    return (
      <span
        key={id}
        role="checkbox"
        aria-checked={included}
        aria-disabled="true"
        className={`flex min-h-11 items-center justify-between gap-2 rounded-[10px] border px-3 py-2 text-[13px] font-semibold ${
          included ? 'border-[#8B5CF6] bg-[#7C5CFF]/[0.16]' : lockedClass
        }`}
      >
        <span>
          {label}
          {detail && <span className="block text-[12px] font-medium tabular-nums">{detail}</span>}
        </span>
        {included ? (
          <Check aria-hidden="true" className="h-4 w-4 text-[#A78BFA]" />
        ) : (
          <Lock aria-hidden="true" className="h-3.5 w-3.5" />
        )}
      </span>
    );
  };

  return (
    <div className="mx-auto flex w-full max-w-[1060px] flex-col gap-4">
      <h1 className="text-[20px] font-extrabold tracking-[-0.02em]">Alerts</h1>

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-[1.2fr_1fr]">
        <section className={`rounded-[16px] border p-5 backdrop-blur-sm ${panel}`}>
          <div className="flex items-center justify-between gap-3">
            <div className="min-w-0">
              <h2 id="job-alerts-label" className="text-[14.5px] font-bold">
                Job alerts
              </h2>
              <p className={`mt-0.5 text-[12.5px] ${enabled ? 'truncate' : ''} ${mutedText}`}>
                {enabled
                  ? `On, sent to ${email}`
                  : unsubscribed
                    ? 'You unsubscribed from our emails. Switch this on to get them again.'
                    : 'Paused'}
              </p>
            </div>
            <button
              type="button"
              role="switch"
              aria-checked={enabled}
              aria-labelledby="job-alerts-label"
              onClick={() => onEnabledChange(!enabled)}
              className={`inline-flex h-[26px] w-[46px] shrink-0 cursor-pointer items-center rounded-full p-[3px] transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] ${
                enabled ? 'bg-[#7C5CFF]' : isLight ? 'bg-[#A79FC6]' : 'bg-white/25'
              }`}
            >
              <span
                className={`h-[20px] w-[20px] rounded-full bg-white shadow-sm transition-transform ${
                  enabled ? 'translate-x-[20px]' : ''
                }`}
              />
            </button>
          </div>

          <div role="group" aria-labelledby="dashboard-channels-label" className="mt-5">
            <div className="mb-2 flex items-center justify-between gap-2">
              <h3 id="dashboard-channels-label" className="text-[13px] font-bold">
                Channels
              </h3>
              <span className={`text-[12px] ${mutedText}`}>WhatsApp and SMS coming soon</span>
            </div>
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-3">
              {ALERT_CHANNELS.map(({ id, label }) =>
                renderOption(id, label, FREE_PLAN_ALERTS.channels.includes(id))
              )}
            </div>
          </div>

          <div role="group" aria-labelledby="dashboard-times-label" className="mt-5">
            <div className="mb-2 flex items-center justify-between gap-2">
              <h3 id="dashboard-times-label" className="text-[13px] font-bold">
                Delivery time
              </h3>
              <span className={`text-[12px] tabular-nums ${mutedText}`}>
                {canChoose
                  ? `${slots.length} of ${maxSlots} chosen`
                  : 'Pro and Premium include 3 times a day'}
              </span>
            </div>
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-3">
              {ALERT_SLOTS.map(({ id, label, time }) =>
                canChoose
                  ? renderTime(id, label, time)
                  : renderOption(id, label, slots.includes(id), time)
              )}
            </div>
          </div>

        </section>

        <div className="flex flex-col gap-4">
        <section
          aria-labelledby="on-demand-heading"
          className={`rounded-[16px] border p-5 backdrop-blur-sm ${panel}`}
        >
          <div className="flex items-start gap-3">
            <span
              aria-hidden="true"
              className={`flex h-10 w-10 shrink-0 items-center justify-center rounded-[12px] ${
                isLight ? 'bg-[#F1ECFF] text-[#7C3AED]' : 'bg-[#7C5CFF]/[0.18] text-[#C4B5FD]'
              }`}
            >
              <Zap className="h-5 w-5" />
            </span>
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-2">
                <h2 id="on-demand-heading" className="text-[14.5px] font-bold">
                  On-demand email
                </h2>
                <span
                  className={`rounded-[6px] px-1.5 py-[2px] text-[10px] font-bold tracking-[0.06em] ${
                    isLight ? 'bg-[#FFF0E0] text-[#C2410C]' : 'bg-[#422312] text-[#FB923C]'
                  }`}
                >
                  PREMIUM
                </span>
              </div>
              <p className={`mt-0.5 text-[12.5px] ${mutedText}`}>
                {onDemand
                  ? 'Get your new matching jobs now, without waiting for the next alert.'
                  : 'Premium can ask for an email with new jobs at any time.'}
              </p>
            </div>
          </div>

          {onDemand && (
            <div aria-label="On-demand progress" className="mt-4 grid grid-cols-3 gap-2">
              {['Asked', 'Finding jobs', 'Email sent'].map((label, index) => {
                const done = index < onDemandStep;
                const current = index === onDemandStep && onDemandPending;
                return (
                  <div key={label} className="flex flex-col gap-1.5">
                    <span
                      aria-hidden="true"
                      className={`h-1 rounded-full ${
                        done ? 'bg-[#8B5CF6]' : current ? 'animate-pulse bg-[#8B5CF6]/60' : isLight ? 'bg-[#ECE8FA]' : 'bg-white/[0.08]'
                      }`}
                    />
                    <span
                      className={`flex items-center gap-1 text-[11.5px] font-semibold ${
                        done || current ? '' : mutedText
                      }`}
                    >
                      {done && <Check aria-hidden="true" className="h-3 w-3 text-[#A78BFA]" />}
                      {current && <Loader2 aria-hidden="true" className="h-3 w-3 animate-spin" />}
                      {label}
                    </span>
                  </div>
                );
              })}
            </div>
          )}

          <div className="mt-4 flex flex-wrap items-center justify-between gap-3">
            <p className={`text-[12px] tabular-nums ${mutedText}`}>
              {onDemand ? (
                <>
                  One a day · {usedToday ? 'none' : '1'} left today
                  {lastOnDemand && (
                    <span className="block">Last one {formatSentAt(lastOnDemand.sentAt)}</span>
                  )}
                </>
              ) : (
                'Upgrade to Premium to use it.'
              )}
            </p>
            <button
              type="button"
              disabled={!onDemand || !enabled || isSending || onDemandPending}
              onClick={sendNow}
              className="inline-flex h-10 shrink-0 items-center gap-2 rounded-[10px] bg-[#7C5CFF] px-4 text-[13px] font-semibold text-white enabled:cursor-pointer enabled:hover:bg-[#6D4AF0] disabled:opacity-50"
            >
              {isSending ? (
                <Loader2 aria-hidden="true" className="h-4 w-4 animate-spin" />
              ) : (
                <Send aria-hidden="true" className="h-4 w-4" />
              )}
              Send me new jobs now
            </button>
          </div>
        </section>

        <section className={`flex flex-col rounded-[16px] border p-5 backdrop-blur-sm ${panel}`}>
          <h2 className="text-[14.5px] font-bold">Recent alerts</h2>
          {onDemandPending && (
            <p
              role="status"
              className={`mt-3 flex items-start gap-2 rounded-[10px] border border-current/20 px-3 py-2 text-[12.5px] ${mutedText}`}
            >
              <Loader2 aria-hidden="true" className="mt-0.5 h-3.5 w-3.5 shrink-0 animate-spin" />
              <span>
                Your on-demand email is on its way. It usually arrives within a few minutes and is listed
                here once it is sent. Reload the page to see it.
              </span>
            </p>
          )}
          {recentAlerts.length > 0 ? (
            <ul className="mt-3 space-y-3">
              {recentAlerts.map(({ id, slot, sentAt, jobCount }) => (
                <li key={id} className="flex items-center justify-between gap-3 text-[13px]">
                  <span>
                    <span className="block font-semibold">
                      {slot === 'on_demand'
                        ? 'On-demand'
                        : (ALERT_SLOTS.find((option) => option.id === slot)?.label ?? slot)}{' '}
                      email
                    </span>
                    <span className={`text-[12px] tabular-nums ${mutedText}`}>
                      {formatSentAt(sentAt)}
                    </span>
                  </span>
                  <span
                    className={`shrink-0 text-[12.5px] font-semibold tabular-nums ${mutedText}`}
                  >
                    {jobCount} {jobCount === 1 ? 'job' : 'jobs'}
                  </span>
                </li>
              ))}
            </ul>
          ) : (
            <div className="flex flex-1 flex-col items-center justify-center py-10 text-center">
              <Clock aria-hidden="true" className="h-7 w-7 text-[#8B5CF6]" />
              <p className="mt-3 text-[13.5px] font-semibold">No alerts sent yet</p>
            </div>
          )}
        </section>
        </div>
      </div>
    </div>
  );
}
