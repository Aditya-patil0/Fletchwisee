import { useEffect, useState } from 'react';
import { Download, Loader2 } from 'lucide-react';
import { getInsights, type Insights } from '../api/admin';
import { errorMessage } from '../api/client';
import { formatInr, formatPercent, SERIES_COLORS } from '../lib/chart';
import { downloadCsv } from '../lib/download';
import { getAdminStyles, type Theme } from '../lib/theme';
import { BarList, ColumnChart } from './AdminCharts';

interface AdminInsightsTabProps {
  theme: Theme;
  onNotify: (message: string) => void;
}

const PERIODS = { 'Last 7 days': 7, 'Last 14 days': 14, 'Last 30 days': 30 };
type Period = keyof typeof PERIODS;

const SLOTS = ['morning', 'afternoon', 'evening'] as const;

/** "2026-12-09" as "Dec 9". */
function dayLabel(date: string): string {
  return new Date(`${date}T00:00:00`).toLocaleDateString('en-US', {
    month: 'short',
    day: 'numeric',
  });
}

function plural(count: number, one: string, many: string): string {
  return `${count.toLocaleString('en-IN')} ${count === 1 ? one : many}`;
}

/** How the app performs: emails, new jobs, fetch runs and sign-ups, from `GET /api/admin/insights`. */
export function AdminInsightsTab({ theme, onNotify }: AdminInsightsTabProps) {
  const { button } = getAdminStyles(theme);
  const [period, setPeriod] = useState<Period>('Last 14 days');
  const [insights, setInsights] = useState<Insights | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let ignore = false;
    getInsights(PERIODS[period]).then(
      (loaded) => {
        if (ignore) return;
        setInsights(loaded);
        setError(null);
      },
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, [period]);

  const handleExport = () => {
    if (!insights) return;
    downloadCsv(`fletchwisee-insights-${insights.from}-to-${insights.to}.csv`, [
      [
        'Date',
        'Morning emails',
        'Afternoon emails',
        'Evening emails',
        'On-demand emails',
        'New jobs',
        'Matched jobs',
        'Revenue (INR)',
      ],
      ...insights.days.map((d) => [
        d.date,
        d.sentMorning,
        d.sentAfternoon,
        d.sentEvening,
        d.sentOnDemand,
        d.jobsNew,
        d.jobsMatched,
        d.revenuePaise / 100,
      ]),
    ]);
    onNotify('Insights exported.');
  };

  return (
    <>
      <div className="flex flex-wrap items-center gap-3">
        <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">Insights</h1>
        <select
          aria-label="Period"
          value={period}
          onChange={(e) => setPeriod(e.target.value as Period)}
          className={`h-9 cursor-pointer rounded-[10px] border px-3 text-[12.5px] font-semibold focus:outline-none focus:ring-2 focus:ring-[#5B45F5] sm:ml-auto ${button}`}
        >
          {Object.keys(PERIODS).map((name) => (
            // The browser draws the list itself, so set its colours for both themes.
            <option key={name} className="bg-white text-[#141122]">
              {name}
            </option>
          ))}
        </select>
        <button
          type="button"
          onClick={handleExport}
          disabled={!insights}
          className={`inline-flex h-9 cursor-pointer items-center gap-1.5 rounded-[9px] border px-3 text-[12.5px] font-semibold disabled:cursor-default disabled:opacity-60 ${button}`}
        >
          <Download aria-hidden="true" className="h-3.5 w-3.5" />
          Export CSV
        </button>
      </div>

      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}
      {!insights && !error && (
        <Loader2
          role="status"
          aria-label="Loading"
          className="mx-auto my-16 h-6 w-6 animate-spin text-[#8B6BFF]"
        />
      )}
      {insights && <Performance theme={theme} insights={insights} />}
    </>
  );
}

interface StatProps {
  theme: Theme;
  label: string;
  value: string;
  note: string;
}

function Stat({ theme, label, value, note }: StatProps) {
  const { panel, mutedText } = getAdminStyles(theme);
  return (
    <section aria-label={label} className={`rounded-[14px] border p-4 ${panel}`}>
      <p className={`text-[12px] font-semibold ${mutedText}`}>{label}</p>
      <p className="mt-1 text-[24px] font-extrabold tracking-[-0.02em]">{value}</p>
      <p className={`mt-1 text-[12px] ${mutedText}`}>{note}</p>
    </section>
  );
}

function Performance({ theme, insights }: { theme: Theme; insights: Insights }) {
  const { emails, days, runs, revenue } = insights;
  const goodRuns = runs.filter((run) => run.status === 'success').length;
  const span = `${dayLabel(insights.from)} to ${dayLabel(insights.to)}`;
  const delivered = emails.sent - emails.bounced - emails.complained;

  return (
    <>
      <div className="grid grid-cols-1 gap-3.5 sm:grid-cols-2 xl:grid-cols-4">
        <Stat
          theme={theme}
          label="Emails delivered"
          value={
            emails.sent + emails.failed === 0
              ? '—'
              : formatPercent(delivered, emails.sent + emails.failed)
          }
          note={`${plural(delivered, 'email', 'emails')}, ${emails.failed} failed`}
        />
        <Stat
          theme={theme}
          label="Bounced or spam"
          value={
            emails.sent === 0 ? '—' : formatPercent(emails.bounced + emails.complained, emails.sent)
          }
          note={`${emails.bounced} bounced, ${emails.complained} marked as spam`}
        />
        <Stat
          theme={theme}
          label="Average send delay"
          value={
            emails.averageSendDelaySeconds === null ? '—' : `${emails.averageSendDelaySeconds} s`
          }
          note="From prepared to sent"
        />
        <Stat
          theme={theme}
          label="Successful fetch runs"
          value={runs.length === 0 ? '—' : formatPercent(goodRuns, runs.length)}
          note={`${goodRuns} of ${runs.length} · ${plural(insights.signedUp, 'sign-up', 'sign-ups')}, ${insights.onboarded} onboarded`}
        />
      </div>

      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-3">
        <Stat
          theme={theme}
          label="Revenue"
          value={formatInr(revenue.revenuePaise / 100)}
          note={`${plural(revenue.payments, 'payment', 'payments')} captured, ${span}`}
        />
        <Stat
          theme={theme}
          label="Paid users"
          value={revenue.paidUsers.toLocaleString('en-IN')}
          note="Now, with a plan that has not ended"
        />
        <Stat
          theme={theme}
          label="Payments to review"
          value={revenue.toReview.toLocaleString('en-IN')}
          note="Paid, but not applied to a plan. Check them in Razorpay"
        />
      </div>

      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-2">
        <ColumnChart
          theme={theme}
          title="Revenue by day"
          note={`Captured payments a day, ${span}`}
          format={(rupees) => formatInr(rupees)}
          series={[{ name: 'Revenue', color: SERIES_COLORS.blue }]}
          points={days.map((d) => ({ label: dayLabel(d.date), values: [d.revenuePaise / 100] }))}
        />
        <ColumnChart
          theme={theme}
          title="Emails sent"
          note={`A day, by time of day and on demand, ${span}`}
          stacked
          series={[
            { name: 'Morning', color: SERIES_COLORS.blue },
            { name: 'Afternoon', color: SERIES_COLORS.orange },
            { name: 'Evening', color: SERIES_COLORS.violet },
            { name: 'On demand', color: SERIES_COLORS.teal },
          ]}
          points={days.map((d) => ({
            label: dayLabel(d.date),
            values: [d.sentMorning, d.sentAfternoon, d.sentEvening, d.sentOnDemand],
          }))}
        />
        <ColumnChart
          theme={theme}
          title="New jobs"
          note={`A day, and how many match a role, ${span}`}
          series={[
            { name: 'Fetched', color: SERIES_COLORS.blue },
            { name: 'Matched', color: SERIES_COLORS.orange },
          ]}
          points={days.map((d) => ({
            label: dayLabel(d.date),
            values: [d.jobsNew, d.jobsMatched],
          }))}
        />
        <FetchHistory theme={theme} insights={insights} />
      </div>

      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-2">
        <BarList
          theme={theme}
          title="Top roles"
          note={`Matched jobs, ${span}`}
          items={insights.topRoles.map((r) => ({
            label: r.name,
            value: r.count,
            text: String(r.count),
          }))}
        />
        <BarList
          theme={theme}
          title="Top companies"
          note="Open jobs now"
          items={insights.topCompanies.map((c) => ({
            label: c.name,
            value: c.count,
            text: String(c.count),
          }))}
        />
      </div>
    </>
  );
}

type RunStatus = Insights['runs'][number]['status'] | 'none';

// Each status also has a mark, so it never depends on colour alone.
const RUN_MARKS: Record<RunStatus, { label: string; color: string; mark: string }> = {
  success: { label: 'Success', color: 'bg-[#22C55E]', mark: '' },
  partial: { label: 'Partial', color: 'bg-[#F59E0B]', mark: 'P' },
  failed: { label: 'Failed', color: 'bg-[#F87171]', mark: 'F' },
  running: { label: 'Running', color: 'bg-[#60A5FA]', mark: 'R' },
  none: { label: 'No run', color: 'bg-white/10', mark: '' },
};

/** One square per slot and day: days across, times of day down. The last 14 days fit on a phone. */
function FetchHistory({ theme, insights }: { theme: Theme; insights: Insights }) {
  const { panel, mutedText } = getAdminStyles(theme);
  const days = insights.days.slice(-14);
  const statusOf = (date: string, slot: string): RunStatus =>
    insights.runs.find((run) => run.date === date && run.slot === slot)?.status ?? 'none';
  const counts = (Object.keys(RUN_MARKS) as RunStatus[])
    .filter((status) => status !== 'none')
    .map((status) => ({
      status,
      count: insights.runs.filter((run) => run.status === status).length,
    }));

  return (
    <section
      aria-labelledby="history-heading"
      className={`min-w-0 rounded-[14px] border p-4 sm:p-5 ${panel}`}
    >
      <h2 id="history-heading" className="text-[15px] font-bold">
        Fetch runs
      </h2>
      <p className={`text-[12px] ${mutedText}`}>
        {dayLabel(days[0].date)} to {dayLabel(insights.to)}
      </p>
      {/* `relative` keeps the hidden text inside the card. */}
      <table className="relative mt-3 w-full table-fixed border-separate border-spacing-0.5 text-[11px]">
        {/* Sets the label width; the hidden heading row cannot. */}
        <colgroup>
          <col className="w-16" />
        </colgroup>
        <thead className="sr-only">
          <tr>
            <th>Time</th>
            {days.map((day) => (
              <th key={day.date}>{dayLabel(day.date)}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {SLOTS.map((slot) => (
            <tr key={slot}>
              <th className={`text-left font-medium capitalize ${mutedText}`}>{slot}</th>
              {days.map((day) => {
                const status = statusOf(day.date, slot);
                return (
                  <td
                    key={day.date}
                    title={`${dayLabel(day.date)}, ${slot}: ${RUN_MARKS[status].label}`}
                    className={`h-6 rounded-[3px] text-center font-bold text-[#141122] ${RUN_MARKS[status].color}`}
                  >
                    <span aria-hidden="true">{RUN_MARKS[status].mark}</span>
                    <span className="sr-only">{RUN_MARKS[status].label}</span>
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
      <ul className="mt-3 space-y-1.5 text-[12.5px]">
        {counts.map(({ status, count }) => (
          <li key={status} className="flex items-center gap-2">
            <span
              aria-hidden="true"
              className={`flex h-4 w-4 items-center justify-center rounded-[3px] text-[10px] font-bold text-[#141122] ${RUN_MARKS[status].color}`}
            >
              {RUN_MARKS[status].mark}
            </span>
            {RUN_MARKS[status].label}
            <strong className="ml-auto">{count}</strong>
          </li>
        ))}
      </ul>
    </section>
  );
}
