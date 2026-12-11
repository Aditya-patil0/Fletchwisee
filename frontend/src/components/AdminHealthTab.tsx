import React, { useState } from 'react';
import { AlertTriangle, CheckCircle2 } from 'lucide-react';
import {
  hasFailedEmail,
  isFailing,
  type AdminActivity,
  type AdminCompany,
  type AdminFetchRun,
  type AdminUser,
} from '../data/adminData';
import { getAdminStyles, type Theme } from '../lib/theme';
import { Dialog } from './Dialog';

interface AdminHealthTabProps {
  theme: Theme;
  companies: AdminCompany[];
  users: AdminUser[];
  /** Newest first. */
  fetchRuns: AdminFetchRun[];
  /** Newest first. */
  activity: AdminActivity[];
  onOpenFailingCompanies: () => void;
  onOpenFailedEmails: () => void;
  onOpenActivity: () => void;
}

// Days covered by each period. Today is day 0.
const PERIODS = { Today: 1, 'Last 7 days': 7, 'Last 30 days': 30 };
type Period = keyof typeof PERIODS;

const PLAN_COLORS = [
  { plan: 'free', label: 'Free', color: '#3B82F6' },
  { plan: 'pro', label: 'Pro', color: '#8B5CF6' },
  { plan: 'premium', label: 'Premium', color: '#F97316' },
] as const;

const RING_RADIUS = 21;
const RING_LENGTH = 2 * Math.PI * RING_RADIUS;
const ACTIVITY_COUNT = 5;

const RUN_COLORS: Record<AdminFetchRun['status'], string> = {
  Success: 'bg-[#22C55E]',
  Partial: 'bg-[#F59E0B]',
  Failed: 'bg-[#EF4444]',
};

function getTimeGreeting(): string {
  const hour = new Date().getHours();
  if (hour < 12) return 'Good morning';
  return hour < 17 ? 'Good afternoon' : 'Good evening';
}

function plural(count: number, one: string, many: string): string {
  return `${count} ${count === 1 ? one : many}`;
}

/** How the app is doing: users, emails, fetch runs and what needs an admin. */
export function AdminHealthTab({
  theme,
  companies,
  users,
  fetchRuns,
  activity,
  onOpenFailingCompanies,
  onOpenFailedEmails,
  onOpenActivity,
}: AdminHealthTabProps) {
  const { panel, mutedText, button, divide } = getAdminStyles(theme);
  const [period, setPeriod] = useState<Period>('Today');
  const [openRun, setOpenRun] = useState<AdminFetchRun | null>(null);

  const days = PERIODS[period];
  const newUsers = users.filter((user) => user.joinedDaysAgo < days).length;
  const emails = users.flatMap((user) => user.emails).filter((email) => email.daysAgo < days);
  const sent = emails.filter((email) => email.status === 'Sent').length;
  const lastRun = fetchRuns[0];

  const planCounts = PLAN_COLORS.map(
    ({ plan }) => users.filter((user) => user.plan === plan).length
  );
  // One arc per plan; each starts where the ones before it end.
  const arcs = PLAN_COLORS.map(({ plan, color }, index) => ({
    plan,
    color,
    length: (planCounts[index] / users.length) * RING_LENGTH,
    offset:
      (planCounts.slice(0, index).reduce((sum, count) => sum + count, 0) / users.length) *
      RING_LENGTH,
  }));

  const failingCount = companies.filter(isFailing).length;
  const failedEmailUsers = users.filter(hasFailedEmail).length;
  const lastRunOk = lastRun.status === 'Success';
  const issueCount = [failingCount > 0, failedEmailUsers > 0, !lastRunOk].filter(Boolean).length;

  const card = `rounded-[14px] border p-4 ${panel}`;
  const cardLabel = `text-[11px] font-bold tracking-[0.06em] uppercase ${mutedText}`;
  const bigNumber = 'text-[24px] font-extrabold tracking-[-0.02em] tabular-nums';
  const smallButton = `h-7 shrink-0 cursor-pointer rounded-[7px] border px-3 text-[12px] font-semibold transition-colors ${button}`;

  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">
          {getTimeGreeting()}, here&apos;s how Fletchwise is doing
        </h1>
        <select
          aria-label="Period"
          value={period}
          onChange={(e) => setPeriod(e.target.value as Period)}
          className={`h-9 cursor-pointer rounded-[10px] border px-3 text-[12.5px] font-semibold focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${button}`}
        >
          {Object.keys(PERIODS).map((name) => (
            // The browser draws the list itself, so set its colours for both themes.
            <option key={name} className="bg-white text-[#141122]">
              {name}
            </option>
          ))}
        </select>
      </div>

      <div className="grid grid-cols-1 gap-3.5 sm:grid-cols-2 xl:grid-cols-4">
        <section aria-label="Total users" className={card}>
          <p className={cardLabel}>Total users</p>
          <p className={`mt-1.5 ${bigNumber}`}>{users.length}</p>
          <p className={`mt-2 text-[12px] ${mutedText}`}>
            {newUsers} new · {period.toLowerCase()}
          </p>
        </section>

        <section aria-label="Plan split" className={`flex justify-between gap-2 ${card}`}>
          <div>
            <p className={cardLabel}>Plan split</p>
            <ul className="mt-2 space-y-0.5 text-[12px] tabular-nums">
              {PLAN_COLORS.map(({ plan, label, color }, index) => (
                <li key={plan} className="flex items-center gap-1.5">
                  <span className="h-1.5 w-1.5 rounded-full" style={{ backgroundColor: color }} />
                  {label} {planCounts[index]}
                </li>
              ))}
            </ul>
          </div>
          <svg aria-hidden="true" viewBox="0 0 56 56" className="h-14 w-14 shrink-0 -rotate-90">
            {arcs.map(({ plan, color, length, offset }) => (
              <circle
                key={plan}
                cx="28"
                cy="28"
                r={RING_RADIUS}
                fill="none"
                stroke={color}
                strokeWidth="6.5"
                strokeDasharray={`${length} ${RING_LENGTH}`}
                strokeDashoffset={-offset}
              />
            ))}
          </svg>
        </section>

        <section aria-label="Emails" className={card}>
          <p className={cardLabel}>Emails</p>
          <p className="mt-1.5">
            <span className={bigNumber}>{sent}</span>{' '}
            <span className={`text-[13px] ${mutedText}`}>sent</span>
          </p>
          <p className={`mt-2 text-[12px] ${mutedText}`}>
            {emails.length - sent} failed · {period.toLowerCase()}
          </p>
        </section>

        <section aria-label="Last fetch run" className={card}>
          <p className={cardLabel}>Last fetch run</p>
          <p className="mt-2 flex items-center gap-2 text-[13px] font-semibold">
            <span className={`h-2 w-2 rounded-full ${RUN_COLORS[lastRun.status]}`} />
            {lastRun.slot} · {lastRun.status}
          </p>
          <p className="mt-2.5 text-[12.5px] font-semibold tabular-nums">
            {lastRun.companiesTotal} companies · {lastRun.jobsNew} new jobs
          </p>
          <p className={`mt-0.5 text-[12px] ${mutedText}`}>
            {lastRun.day}, {lastRun.time}
          </p>
        </section>
      </div>

      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-2">
        <section aria-labelledby="attention-heading" className={`sm:p-5 ${card}`}>
          <div className="flex items-center gap-2.5">
            <h2 id="attention-heading" className="text-[15.5px] font-bold">
              Needs attention
            </h2>
            <span className={`text-[12px] font-semibold ${mutedText}`}>
              {issueCount === 0 ? 'All clear' : plural(issueCount, 'issue', 'issues')}
            </span>
          </div>
          <ul className={`mt-3 divide-y ${divide}`}>
            <AttentionRow
              ok={failingCount === 0}
              text={
                failingCount === 0
                  ? 'No company keeps failing'
                  : `${plural(failingCount, 'company', 'companies')} failed 5 or more times in a row`
              }
            >
              <button
                type="button"
                aria-label="Open failing companies"
                onClick={onOpenFailingCompanies}
                className={smallButton}
              >
                Open
              </button>
            </AttentionRow>
            <AttentionRow
              ok={failedEmailUsers === 0}
              text={
                failedEmailUsers === 0
                  ? 'No recent email failed'
                  : `${plural(failedEmailUsers, 'user', 'users')} with a failed email`
              }
            >
              <button
                type="button"
                aria-label="Open users with a failed email"
                onClick={onOpenFailedEmails}
                className={smallButton}
              >
                Open
              </button>
            </AttentionRow>
            <AttentionRow
              ok={lastRunOk}
              text={`The last fetch run ${
                { Success: 'succeeded', Partial: 'was partial', Failed: 'failed' }[lastRun.status]
              }`}
            >
              <button
                type="button"
                aria-label="View the last fetch run"
                onClick={() => setOpenRun(lastRun)}
                className={smallButton}
              >
                View
              </button>
            </AttentionRow>
          </ul>
        </section>

        <section aria-labelledby="runs-heading" className={`sm:p-5 ${card}`}>
          <h2 id="runs-heading" className="text-[15.5px] font-bold">
            Fetch runs
          </h2>
          <ul className={`mt-3 divide-y ${divide}`}>
            {fetchRuns.map((run) => (
              <li key={run.id} className="flex items-center justify-between gap-3 py-2.5">
                <div className="flex min-w-0 items-start gap-2.5">
                  <span
                    className={`mt-[5px] h-2 w-2 shrink-0 rounded-full ${RUN_COLORS[run.status]}`}
                  />
                  <div className="min-w-0">
                    <p className="text-[13px] font-semibold">
                      {run.day}, {run.slot.toLowerCase()} · {run.status}
                    </p>
                    <p className={`mt-0.5 text-[12px] tabular-nums ${mutedText}`}>
                      {run.companiesTotal} companies, {run.failedCompanies.length} failed ·{' '}
                      {run.jobsNew} new jobs
                    </p>
                  </div>
                </div>
                <button
                  type="button"
                  aria-label={`View the run of ${run.day.toLowerCase()}, ${run.slot.toLowerCase()}`}
                  onClick={() => setOpenRun(run)}
                  className={smallButton}
                >
                  View
                </button>
              </li>
            ))}
          </ul>
        </section>
      </div>

      <section aria-labelledby="activity-heading" className={`sm:p-5 ${card}`}>
        <div className="flex items-center justify-between gap-3">
          <h2 id="activity-heading" className="text-[15.5px] font-bold">
            Recent activity
          </h2>
          <button
            type="button"
            aria-label="View all activity"
            onClick={onOpenActivity}
            className={smallButton}
          >
            View all
          </button>
        </div>
        <p className={`mt-0.5 text-[12px] ${mutedText}`}>Changes made by admins</p>
        <ul className={`mt-2 divide-y ${divide}`}>
          {activity.slice(0, ACTIVITY_COUNT).map((entry) => (
            <li key={entry.id} className="flex justify-between gap-3 py-2.5 text-[13px]">
              <span className="min-w-0 font-medium break-words">{entry.message}</span>
              <span className={`shrink-0 text-[12px] ${mutedText}`}>{entry.time}</span>
            </li>
          ))}
        </ul>
      </section>

      {openRun && (
        <Dialog
          labelledBy="run-heading"
          onClose={() => setOpenRun(null)}
          className="max-w-[440px] p-6"
        >
          <h2 id="run-heading" className="text-[17px] font-bold">
            {openRun.day}, {openRun.slot.toLowerCase()} run
          </h2>
          <dl className="mt-4 grid grid-cols-[130px_1fr] gap-y-2 text-[13px]">
            <dt className="text-[#5E5878]">Started</dt>
            <dd className="font-semibold">{openRun.time}</dd>
            <dt className="text-[#5E5878]">Status</dt>
            <dd className="font-semibold">{openRun.status}</dd>
            <dt className="text-[#5E5878]">Companies</dt>
            <dd className="font-semibold">{openRun.companiesTotal}</dd>
            <dt className="text-[#5E5878]">New jobs</dt>
            <dd className="font-semibold">{openRun.jobsNew}</dd>
            <dt className="text-[#5E5878]">Failed companies</dt>
            <dd className="font-semibold">{openRun.failedCompanies.join(', ') || 'None'}</dd>
          </dl>
          <div className="mt-5 flex justify-end">
            <button
              type="button"
              onClick={() => setOpenRun(null)}
              className="h-9 cursor-pointer rounded-[9px] bg-[#2563EB] px-4 text-[13px] font-semibold text-white hover:bg-[#1D4ED8]"
            >
              Close
            </button>
          </div>
        </Dialog>
      )}
    </>
  );
}

interface AttentionRowProps {
  ok: boolean;
  text: string;
  /** The button that shows more. Hidden when there is nothing to look at. */
  children: React.ReactNode;
}

function AttentionRow({ ok, text, children }: AttentionRowProps) {
  return (
    <li className="flex min-h-12 items-center justify-between gap-3 py-2.5">
      <span className="flex min-w-0 items-center gap-2.5 text-[13px] font-medium">
        {ok ? (
          <CheckCircle2 aria-hidden="true" className="h-4 w-4 shrink-0 text-[#22C55E]" />
        ) : (
          <AlertTriangle aria-hidden="true" className="h-4 w-4 shrink-0 text-[#F59E0B]" />
        )}
        {text}
      </span>
      {!ok && children}
    </li>
  );
}
