import { useEffect, useState } from 'react';
import { AlertTriangle, CheckCircle2, Info, Loader2, XCircle } from 'lucide-react';
import { getHealth, runFetch, type FetchRun, type Health } from '../api/admin';
import { errorMessage } from '../api/client';
import { describeActivity } from '../lib/adminActivity';
import { getAdminStyles, type Theme } from '../lib/theme';
import { formatTimeAgo } from '../lib/timeAgo';
import { Dialog } from './Dialog';

interface AdminHealthTabProps {
  theme: Theme;
  onOpenFailingCompanies: () => void;
  onOpenFailedEmails: () => void;
  onOpenActivity: () => void;
  onNotify: (message: string) => void;
}

// Days covered by each period, as the API counts them.
const PERIODS = { Today: 1, 'Last 7 days': 7, 'Last 30 days': 30 };
type Period = keyof typeof PERIODS;

const PLAN_COLORS = [
  { plan: 'free', label: 'Free', color: '#3B82F6' },
  { plan: 'pro', label: 'Pro', color: '#8B5CF6' },
  { plan: 'premium', label: 'Premium', color: '#F97316' },
] as const;

const RING_RADIUS = 21;
const RING_LENGTH = 2 * Math.PI * RING_RADIUS;

const RUN_COLORS: Record<FetchRun['status'], string> = {
  success: 'bg-[#22C55E]',
  partial: 'bg-[#F59E0B]',
  failed: 'bg-[#EF4444]',
  running: 'bg-[#3B82F6]',
};

const RUN_STATUS: Record<FetchRun['status'], string> = {
  success: 'Success',
  partial: 'Partial',
  failed: 'Failed',
  running: 'Running',
};

function getTimeGreeting(): string {
  const hour = new Date().getHours();
  if (hour < 12) return 'Good morning';
  return hour < 17 ? 'Good afternoon' : 'Good evening';
}

function plural(count: number, one: string, many: string): string {
  return `${count} ${count === 1 ? one : many}`;
}

function capitalize(text: string): string {
  return text.charAt(0).toUpperCase() + text.slice(1);
}

/** "Today, morning" or "12 Dec, evening", in the admin's own time. */
function describeRun(run: FetchRun): string {
  const started = new Date(run.startedAt);
  const isToday = started.toDateString() === new Date().toDateString();
  const day = isToday
    ? 'Today'
    : started.toLocaleDateString('en-IN', { day: 'numeric', month: 'short' });
  return `${day}, ${run.slot}`;
}

function formatTime(date: string): string {
  return new Date(date).toLocaleString('en-IN', {
    day: 'numeric',
    month: 'short',
    hour: 'numeric',
    minute: '2-digit',
  });
}

/** How the app is doing: users, emails, fetch runs and what needs an admin. */
export function AdminHealthTab({
  theme,
  onOpenFailingCompanies,
  onOpenFailedEmails,
  onOpenActivity,
  onNotify,
}: AdminHealthTabProps) {
  const { panel, mutedText, button, divide } = getAdminStyles(theme);
  const [period, setPeriod] = useState<Period>('Today');
  const [health, setHealth] = useState<Health | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [openRun, setOpenRun] = useState<FetchRun | null>(null);
  const [runError, setRunError] = useState<string | null>(null);
  const [starting, setStarting] = useState(false);

  const closeRun = () => {
    setOpenRun(null);
    setRunError(null);
  };

  /** Runs the slot of a failed run again. The run takes minutes, so this only says that it started. */
  const handleRunAgain = async (run: FetchRun) => {
    setStarting(true);
    setRunError(null);
    try {
      const { message } = await runFetch(run.slot);
      closeRun();
      onNotify(message);
    } catch (reason) {
      setRunError(errorMessage(reason));
    }
    setStarting(false);
  };

  useEffect(() => {
    let ignore = false;
    getHealth(PERIODS[period]).then(
      (loaded) => {
        if (ignore) return;
        setHealth(loaded);
        setError(null);
      },
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, [period]);

  const card = `rounded-[14px] border p-4 ${panel}`;
  const cardLabel = `text-[11px] font-bold tracking-[0.06em] uppercase ${mutedText}`;
  const bigNumber = 'text-[24px] font-extrabold tracking-[-0.02em] tabular-nums';
  const smallButton = `h-7 shrink-0 cursor-pointer rounded-[7px] border px-3 text-[12px] font-semibold transition-colors ${button}`;

  const header = (
    <div className="flex flex-wrap items-center justify-between gap-3">
      <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">
        {getTimeGreeting()}, here&apos;s how Fletchwisee is doing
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
  );

  if (!health) {
    return (
      <>
        {header}
        {error ? (
          <p role="alert" className="text-[13px] font-medium text-[#F87171]">
            {error}
          </p>
        ) : (
          <Loader2
            role="status"
            aria-label="Loading"
            className="mx-auto my-16 h-6 w-6 animate-spin text-[#8B6BFF]"
          />
        )}
      </>
    );
  }

  const { users, usersByPlan, emails, lastRun } = health;
  const planCounts = PLAN_COLORS.map(({ plan }) => usersByPlan[plan] ?? 0);
  const planTotal = planCounts.reduce((sum, count) => sum + count, 0) || 1;
  // One arc per plan; each starts where the ones before it end.
  const arcs = PLAN_COLORS.map(({ plan, color }, index) => ({
    plan,
    color,
    length: (planCounts[index] / planTotal) * RING_LENGTH,
    offset:
      (planCounts.slice(0, index).reduce((sum, count) => sum + count, 0) / planTotal) * RING_LENGTH,
  }));
  const sent = emails.byStatus.sent ?? 0;
  const failed =
    (emails.byStatus.failed ?? 0) +
    (emails.byStatus.bounced ?? 0) +
    (emails.byStatus.complained ?? 0);
  const waiting = (emails.byStatus.ready ?? 0) + (emails.byStatus.sending ?? 0);
  const runsById = new Map(health.recentRuns.map((run) => [String(run.id), run]));

  return (
    <>
      {header}
      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}

      <div className="grid grid-cols-1 gap-3.5 sm:grid-cols-2 xl:grid-cols-4">
        <section aria-label="Total users" className={card}>
          <p className={cardLabel}>Total users</p>
          <p className={`mt-1.5 ${bigNumber}`}>{users.total}</p>
          <p className={`mt-2 text-[12px] ${mutedText}`}>
            {users.active} getting alerts · {users.onboarding} in onboarding
          </p>
          {(users.unsubscribed > 0 || users.disabled > 0) && (
            <p className={`text-[12px] ${mutedText}`}>
              {users.unsubscribed} unsubscribed · {users.disabled} disabled
            </p>
          )}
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
            {failed} failed · {waiting} waiting · {period.toLowerCase()}
          </p>
          <p className={`text-[12px] tabular-nums ${mutedText}`}>
            {emails.sentLast24h} of {emails.dailyLimit} a day used
          </p>
        </section>

        <section aria-label="Last fetch run" className={card}>
          <p className={cardLabel}>Last fetch run</p>
          {lastRun ? (
            <>
              <p className="mt-2 flex items-center gap-2 text-[13px] font-semibold">
                <span className={`h-2 w-2 rounded-full ${RUN_COLORS[lastRun.status]}`} />
                {capitalize(lastRun.slot)} · {RUN_STATUS[lastRun.status]}
              </p>
              <p className="mt-2.5 text-[12.5px] font-semibold tabular-nums">
                {lastRun.companiesTotal} companies · {lastRun.jobsNew} new jobs
              </p>
              <p className={`mt-0.5 text-[12px] ${mutedText}`}>{formatTime(lastRun.startedAt)}</p>
            </>
          ) : (
            <p className={`mt-2 text-[12.5px] ${mutedText}`}>No fetch run yet</p>
          )}
        </section>
      </div>

      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-2">
        <section aria-labelledby="attention-heading" className={`sm:p-5 ${card}`}>
          <div className="flex items-center gap-2.5">
            <h2 id="attention-heading" className="text-[15.5px] font-bold">
              Needs attention
            </h2>
            <span className={`text-[12px] font-semibold ${mutedText}`}>
              {health.attention.length === 0
                ? 'All clear'
                : plural(health.attention.length, 'issue', 'issues')}
            </span>
          </div>
          <ul className={`mt-3 divide-y ${divide}`}>
            {health.attention.length === 0 && (
              <li className="flex min-h-12 items-center gap-2.5 py-2.5 text-[13px] font-medium">
                <CheckCircle2 aria-hidden="true" className="h-4 w-4 shrink-0 text-[#22C55E]" />
                Nothing needs an admin right now
              </li>
            )}
            {health.attention.map((item, index) => {
              const run =
                item.entityType === 'fetch_run' ? runsById.get(item.entityId ?? '') : undefined;
              const Icon =
                item.severity === 'error'
                  ? XCircle
                  : item.severity === 'warning'
                    ? AlertTriangle
                    : Info;
              return (
                <li
                  key={`${item.kind}-${item.entityId ?? index}`}
                  className="flex min-h-12 items-center justify-between gap-3 py-2.5"
                >
                  <span className="flex min-w-0 items-start gap-2.5 text-[13px] font-medium">
                    <Icon
                      aria-label={item.severity}
                      className={`mt-0.5 h-4 w-4 shrink-0 ${
                        item.severity === 'error' ? 'text-[#EF4444]' : 'text-[#F59E0B]'
                      }`}
                    />
                    <span className="break-words">{item.message}</span>
                  </span>
                  {item.kind === 'company-failing' && (
                    <button
                      type="button"
                      aria-label="Open failing companies"
                      onClick={onOpenFailingCompanies}
                      className={smallButton}
                    >
                      Open
                    </button>
                  )}
                  {item.kind === 'emails-failed' && (
                    <button
                      type="button"
                      aria-label="Open users with a failed email"
                      onClick={onOpenFailedEmails}
                      className={smallButton}
                    >
                      Open
                    </button>
                  )}
                  {run && (
                    <button
                      type="button"
                      aria-label="View the fetch run"
                      onClick={() => setOpenRun(run)}
                      className={smallButton}
                    >
                      View
                    </button>
                  )}
                </li>
              );
            })}
          </ul>
        </section>

        <section aria-labelledby="runs-heading" className={`sm:p-5 ${card}`}>
          <h2 id="runs-heading" className="text-[15.5px] font-bold">
            Fetch runs
          </h2>
          {health.recentRuns.length === 0 && (
            <p className={`mt-3 text-[13px] ${mutedText}`}>
              No fetch run yet. The fetch worker runs at its slot times once companies are added.
            </p>
          )}
          <ul className={`mt-3 divide-y ${divide}`}>
            {health.recentRuns.map((run) => (
              <li key={run.id} className="flex items-center justify-between gap-3 py-2.5">
                <div className="flex min-w-0 items-start gap-2.5">
                  <span
                    className={`mt-[5px] h-2 w-2 shrink-0 rounded-full ${RUN_COLORS[run.status]}`}
                  />
                  <div className="min-w-0">
                    <p className="text-[13px] font-semibold">
                      {describeRun(run)} · {RUN_STATUS[run.status]}
                    </p>
                    <p className={`mt-0.5 text-[12px] tabular-nums ${mutedText}`}>
                      {run.companiesTotal} companies, {run.companiesFailed} failed · {run.jobsNew}{' '}
                      new jobs
                    </p>
                  </div>
                </div>
                <button
                  type="button"
                  aria-label={`View the run of ${describeRun(run).toLowerCase()}`}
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

      <section aria-labelledby="alerts-heading" className={`sm:p-5 ${card}`}>
        <h2 id="alerts-heading" className="text-[15.5px] font-bold">
          Alerts emailed
        </h2>
        <p className={`mt-0.5 text-[12px] ${mutedText}`}>
          Problems the monitor emailed to every admin in this period, plus the daily report
        </p>
        {health.recentAlerts.length === 0 && (
          <p className={`mt-2 text-[13px] ${mutedText}`}>No alerts in this period.</p>
        )}
        <ul className={`mt-2 divide-y ${divide}`}>
          {health.recentAlerts.map((alert) => (
            <li key={alert.at + alert.subject} className="flex justify-between gap-3 py-2.5 text-[13px]">
              <span className="min-w-0 break-words font-medium">{alert.subject}</span>
              <span className={`shrink-0 text-[12px] ${mutedText}`}>{formatTimeAgo(alert.at)}</span>
            </li>
          ))}
        </ul>
      </section>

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
        {health.recentActivity.length === 0 && (
          <p className={`mt-2 text-[13px] ${mutedText}`}>No changes yet.</p>
        )}
        <ul className={`mt-2 divide-y ${divide}`}>
          {health.recentActivity.map((entry) => (
            <li key={entry.id} className="flex justify-between gap-3 py-2.5 text-[13px]">
              <span className="min-w-0 break-words">
                <span className="font-medium">{describeActivity(entry)}</span>
                <span className={`block text-[12px] ${mutedText}`}>
                  {entry.actor ?? 'A deleted admin'}
                </span>
              </span>
              <span className={`shrink-0 text-[12px] ${mutedText}`}>{formatTimeAgo(entry.at)}</span>
            </li>
          ))}
        </ul>
      </section>

      {openRun && (
        <Dialog labelledBy="run-heading" onClose={closeRun} className="max-w-[440px] p-6">
          <h2 id="run-heading" className="text-[17px] font-bold">
            {describeRun(openRun)} run
          </h2>
          <dl className="mt-4 grid grid-cols-[130px_1fr] gap-y-2 text-[13px]">
            <dt className="text-[#5E5878]">Started</dt>
            <dd className="font-semibold">{formatTime(openRun.startedAt)}</dd>
            <dt className="text-[#5E5878]">Finished</dt>
            <dd className="font-semibold">
              {openRun.finishedAt ? formatTime(openRun.finishedAt) : 'Not finished'}
            </dd>
            <dt className="text-[#5E5878]">Status</dt>
            <dd className="font-semibold">{RUN_STATUS[openRun.status]}</dd>
            <dt className="text-[#5E5878]">Companies</dt>
            <dd className="font-semibold">
              {openRun.companiesTotal}, {openRun.companiesFailed} failed
            </dd>
            <dt className="text-[#5E5878]">Jobs</dt>
            <dd className="font-semibold">
              {openRun.jobsSeen} seen, {openRun.jobsNew} new
            </dd>
            <dt className="text-[#5E5878]">Errors</dt>
            <dd className="font-semibold break-words">{openRun.errorSummary ?? 'None'}</dd>
          </dl>
          {runError && (
            <p role="alert" className="mt-4 text-[12.5px] font-medium break-words text-[#DC2626]">
              {runError}
            </p>
          )}
          <div className="mt-5 flex justify-end gap-2">
            {openRun.status === 'failed' && (
              <button
                type="button"
                disabled={starting}
                onClick={() => void handleRunAgain(openRun)}
                className="h-9 cursor-pointer rounded-[9px] border border-[#D9D4EC] px-4 text-[13px] font-semibold text-[#1F1A33] hover:bg-[#F3F0FB] disabled:cursor-default disabled:opacity-60"
              >
                {starting ? 'Starting…' : `Run the ${openRun.slot} fetch again`}
              </button>
            )}
            <button
              type="button"
              onClick={closeRun}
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
