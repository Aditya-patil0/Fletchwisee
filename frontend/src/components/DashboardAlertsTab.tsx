import { Check, Clock, Lock } from 'lucide-react';
import type { RecentAlert } from '../api/dashboard';
import { ALERT_CHANNELS, ALERT_SLOTS, FREE_PLAN_ALERTS } from '../data/alertOptions';
import { getDashboardStyles, type Theme } from '../lib/theme';

interface DashboardAlertsTabProps {
  theme: Theme;
  email: string;
  enabled: boolean;
  /** Emails that were sent, newest first. */
  recentAlerts: RecentAlert[];
  onEnabledChange: (enabled: boolean) => void;
}

const formatSentAt = (date: string) =>
  new Date(date).toLocaleString('en-IN', {
    day: 'numeric',
    month: 'short',
    hour: 'numeric',
    minute: '2-digit',
  });

/**
 * Alerts tab: pause or resume alerts, and see what the plan includes.
 * Only the Free plan exists, so the channel and time are fixed.
 */
export function DashboardAlertsTab({
  theme,
  email,
  enabled,
  recentAlerts,
  onEnabledChange,
}: DashboardAlertsTabProps) {
  const isLight = theme === 'light';
  const { panel, mutedText } = getDashboardStyles(theme);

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
          included ? 'border-[#2563EB] bg-[#2563EB]/15' : lockedClass
        }`}
      >
        <span>
          {label}
          {detail && <span className="block text-[12px] font-medium tabular-nums">{detail}</span>}
        </span>
        {included ? (
          <Check aria-hidden="true" className="h-4 w-4 text-[#3B82F6]" />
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
              <p className={`mt-0.5 truncate text-[12.5px] ${mutedText}`}>
                {enabled ? `On, sent to ${email}` : 'Paused'}
              </p>
            </div>
            <button
              type="button"
              role="switch"
              aria-checked={enabled}
              aria-labelledby="job-alerts-label"
              onClick={() => onEnabledChange(!enabled)}
              className={`inline-flex h-[26px] w-[46px] shrink-0 cursor-pointer items-center rounded-full p-[3px] transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#8565FF] ${
                enabled ? 'bg-[#2563EB]' : isLight ? 'bg-[#A79FC6]' : 'bg-white/25'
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
              <span className={`text-[12px] ${mutedText}`}>More times coming soon</span>
            </div>
            <div className="grid grid-cols-1 gap-2 sm:grid-cols-3">
              {ALERT_SLOTS.map(({ id, label, time }) =>
                renderOption(id, label, FREE_PLAN_ALERTS.slots.includes(id), time)
              )}
            </div>
          </div>
        </section>

        <section className={`flex flex-col rounded-[16px] border p-5 backdrop-blur-sm ${panel}`}>
          <h2 className="text-[14.5px] font-bold">Recent alerts</h2>
          {recentAlerts.length > 0 ? (
            <ul className="mt-3 space-y-3">
              {recentAlerts.map(({ id, slot, sentAt, jobCount }) => (
                <li key={id} className="flex items-center justify-between gap-3 text-[13px]">
                  <span>
                    <span className="block font-semibold">
                      {ALERT_SLOTS.find((option) => option.id === slot)?.label ?? slot} email
                    </span>
                    <span className={`text-[12px] tabular-nums ${mutedText}`}>
                      {formatSentAt(sentAt)}
                    </span>
                  </span>
                  <span className={`shrink-0 text-[12.5px] font-semibold tabular-nums ${mutedText}`}>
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
  );
}
