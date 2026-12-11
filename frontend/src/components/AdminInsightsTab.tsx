import { useState } from 'react';
import { Download } from 'lucide-react';
import type { AdminCompany, AdminRole } from '../data/adminData';
import {
  AVERAGE_SEND_DELAY_SEC,
  EMAIL_PROBLEMS,
  FUNNEL,
  getRevenue,
  PERFORMANCE_DAYS,
  RECENT_PAYMENTS,
  REVENUE_MONTHS,
  type RunStatus,
} from '../data/adminInsights';
import { formatInr, formatPercent, SERIES_COLORS } from '../lib/chart';
import { downloadCsv } from '../lib/download';
import { getAdminStyles, type Theme } from '../lib/theme';
import { BarList, ColumnChart } from './AdminCharts';
import { FilterChips } from './AdminControls';

interface AdminInsightsTabProps {
  theme: Theme;
  companies: AdminCompany[];
  roles: AdminRole[];
  onNotify: (message: string) => void;
}

const SECTIONS = ['Revenue', 'Performance'] as const;
type Section = (typeof SECTIONS)[number];

const SLOTS = ['Morning', 'Afternoon', 'Evening'];
const TOP_COUNT = 5;

/** The table that "Export CSV" saves for each section. */
function getCsvRows(section: Section): (string | number)[][] {
  if (section === 'Revenue') {
    return [
      ['Month', 'Pro revenue (INR)', 'Premium revenue (INR)', 'Total (INR)', 'Started', 'Cancelled'],
      ...REVENUE_MONTHS.map((month) => {
        const { pro, premium, total } = getRevenue(month);
        return [month.label, pro, premium, total, month.started, month.cancelled];
      }),
    ];
  }
  return [
    ['Date', ...SLOTS.map((slot) => `${slot} emails`), 'New jobs', 'Matched jobs'],
    ...PERFORMANCE_DAYS.map((day) => [day.label, ...day.emails, day.jobsNew, day.jobsMatched]),
  ];
}

/** Trends over time: money coming in, and how well the workers do. */
export function AdminInsightsTab({ theme, companies, roles, onNotify }: AdminInsightsTabProps) {
  const { button, mutedText } = getAdminStyles(theme);
  const [section, setSection] = useState<Section>('Revenue');

  const handleExport = () => {
    downloadCsv(`fletchwise-${section.toLowerCase()}-sample.csv`, getCsvRows(section));
    onNotify(`${section} exported.`);
  };

  return (
    <>
      <div className="flex flex-wrap items-center gap-4">
        <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">Insights</h1>
        <FilterChips<Section>
          theme={theme}
          label="Insights section"
          options={SECTIONS}
          value={section}
          onChange={setSection}
        />
        <button
          type="button"
          onClick={handleExport}
          className={`inline-flex h-9 cursor-pointer items-center gap-1.5 rounded-[9px] border px-3 text-[12.5px] font-semibold sm:ml-auto ${button}`}
        >
          <Download className="h-3.5 w-3.5" />
          Export CSV
        </button>
      </div>
      <p className={`text-[12px] ${mutedText}`}>
        These trends use their own, larger sample, so they do not add up with the other tabs.
      </p>
      {section === 'Revenue' ? (
        <RevenueSection theme={theme} />
      ) : (
        <PerformanceSection theme={theme} companies={companies} roles={roles} />
      )}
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

function RevenueSection({ theme }: { theme: Theme }) {
  const { panel, mutedText, divide } = getAdminStyles(theme);
  const [previous, current] = REVENUE_MONTHS.slice(-2);
  const revenue = getRevenue(current);
  const growth = revenue.total - getRevenue(previous).total;
  const paidBefore = previous.pro + previous.premium;
  const paid = current.pro + current.premium;

  return (
    <>
      <div className="grid grid-cols-1 gap-3.5 sm:grid-cols-2 xl:grid-cols-4">
        <Stat
          theme={theme}
          label="Monthly recurring revenue"
          value={formatInr(revenue.total)}
          note={`${growth < 0 ? '−' : '+'}${formatInr(Math.abs(growth))} vs last month`}
        />
        <Stat
          theme={theme}
          label="Paid users"
          value={String(paid)}
          note={`${paidBefore} at the end of last month`}
        />
        <Stat
          theme={theme}
          label="Average per paid user"
          value={formatInr(Math.round(revenue.total / paid))}
          note="A month"
        />
        <Stat
          theme={theme}
          label="Churn"
          value={formatPercent(current.cancelled, paidBefore)}
          note={`${current.cancelled} of ${paidBefore} cancelled this month`}
        />
      </div>

      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-[1.9fr_1fr]">
        <ColumnChart
          theme={theme}
          title="Monthly revenue"
          note="By plan, last 6 months"
          stacked
          format={formatInr}
          series={[
            { name: 'Pro', color: SERIES_COLORS.violet },
            { name: 'Premium', color: SERIES_COLORS.orange },
          ]}
          points={REVENUE_MONTHS.map((month) => {
            const { pro, premium } = getRevenue(month);
            return { label: month.label, values: [pro, premium] };
          })}
        />
        <BarList
          theme={theme}
          title="Revenue by plan"
          note="This month"
          items={[
            {
              label: 'Pro',
              value: revenue.pro,
              text: `${formatInr(revenue.pro)} · ${formatPercent(revenue.pro, revenue.total)}`,
              color: SERIES_COLORS.violet,
            },
            {
              label: 'Premium',
              value: revenue.premium,
              text: `${formatInr(revenue.premium)} · ${formatPercent(revenue.premium, revenue.total)}`,
              color: SERIES_COLORS.orange,
            },
          ]}
        />
      </div>

      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-3">
        <ColumnChart
          theme={theme}
          title="Subscriptions"
          note="Started and cancelled, last 6 months"
          series={[
            { name: 'Started', color: SERIES_COLORS.blue },
            { name: 'Cancelled', color: SERIES_COLORS.orange },
          ]}
          points={REVENUE_MONTHS.map((month) => ({
            label: month.label,
            values: [month.started, month.cancelled],
          }))}
        />
        <BarList
          theme={theme}
          title="Free to paid"
          note="Share of everyone who signed up"
          items={[
            { label: 'Signed up', value: FUNNEL.signedUp },
            { label: 'Finished onboarding', value: FUNNEL.onboarded },
            { label: 'Paid', value: paid },
          ].map((step) => ({
            ...step,
            text: `${step.value} · ${formatPercent(step.value, FUNNEL.signedUp)}`,
          }))}
        />
        <section
          aria-labelledby="payments-heading"
          className={`min-w-0 rounded-[14px] border p-4 sm:p-5 ${panel}`}
        >
          <h2 id="payments-heading" className="text-[15px] font-bold">
            Recent payments
          </h2>
          <ul className={`mt-2 divide-y ${divide}`}>
            {RECENT_PAYMENTS.map((payment) => (
              <li key={payment.id} className="flex justify-between gap-3 py-2 text-[12.5px]">
                <span className="min-w-0">
                  <span className="block truncate font-medium">{payment.name}</span>
                  <span className={mutedText}>
                    {payment.plan} · {payment.time}
                  </span>
                </span>
                <span className="shrink-0 text-right">
                  <span className="block font-semibold">{formatInr(payment.amountInr)}</span>
                  <span className={payment.status === 'Failed' ? 'font-bold' : mutedText}>
                    {payment.status}
                  </span>
                </span>
              </li>
            ))}
          </ul>
        </section>
      </div>
    </>
  );
}

interface PerformanceSectionProps {
  theme: Theme;
  companies: AdminCompany[];
  roles: AdminRole[];
}

function PerformanceSection({ theme, companies, roles }: PerformanceSectionProps) {
  const sent = PERFORMANCE_DAYS.flatMap((day) => day.emails).reduce((sum, count) => sum + count, 0);
  const { failed, bounced } = EMAIL_PROBLEMS;
  const runs = PERFORMANCE_DAYS.flatMap((day) => day.runs);
  const goodRuns = runs.filter((status) => status === 'Success').length;
  const topRoles = [...roles].sort((a, b) => b.matchedToday - a.matchedToday).slice(0, TOP_COUNT);
  const topCompanies = [...companies].sort((a, b) => b.openJobs - a.openJobs).slice(0, TOP_COUNT);

  return (
    <>
      <div className="grid grid-cols-1 gap-3.5 sm:grid-cols-2 xl:grid-cols-4">
        <Stat
          theme={theme}
          label="Emails delivered"
          value={formatPercent(sent - bounced, sent + failed)}
          note={`${(sent - bounced).toLocaleString('en-IN')} in 14 days, ${failed} failed`}
        />
        <Stat
          theme={theme}
          label="Bounced"
          value={formatPercent(bounced, sent)}
          note={`${bounced} of ${sent.toLocaleString('en-IN')} sent`}
        />
        <Stat
          theme={theme}
          label="Average send delay"
          value={`${AVERAGE_SEND_DELAY_SEC} s`}
          note="From prepared to sent"
        />
        <Stat
          theme={theme}
          label="Successful fetch runs"
          value={formatPercent(goodRuns, runs.length)}
          note={`${goodRuns} of ${runs.length} in 14 days`}
        />
      </div>

      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-2">
        <ColumnChart
          theme={theme}
          title="Emails sent"
          note="A day, by time of day, Nov 26 to Dec 9"
          stacked
          series={[
            { name: 'Morning', color: SERIES_COLORS.blue },
            { name: 'Afternoon', color: SERIES_COLORS.orange },
            { name: 'Evening', color: SERIES_COLORS.violet },
          ]}
          points={PERFORMANCE_DAYS.map((day) => ({ label: day.label, values: day.emails }))}
        />
        <ColumnChart
          theme={theme}
          title="New jobs"
          note="A day, and how many match a role, Nov 26 to Dec 9"
          series={[
            { name: 'Fetched', color: SERIES_COLORS.blue },
            { name: 'Matched', color: SERIES_COLORS.orange },
          ]}
          points={PERFORMANCE_DAYS.map((day) => ({
            label: day.label,
            values: [day.jobsNew, day.jobsMatched],
          }))}
        />
      </div>

      <div className="grid grid-cols-1 gap-3.5 lg:grid-cols-3">
        <FetchHistory theme={theme} />
        <BarList
          theme={theme}
          title="Top roles"
          note="Jobs matched today, from the Catalog tab"
          items={topRoles.map((role) => ({
            label: role.name,
            value: role.matchedToday,
            text: String(role.matchedToday),
          }))}
        />
        <BarList
          theme={theme}
          title="Top companies"
          note="Open jobs, from the Catalog tab"
          items={topCompanies.map((company) => ({
            label: company.name,
            value: company.openJobs,
            text: String(company.openJobs),
          }))}
        />
      </div>
    </>
  );
}

// Each status also has a mark, so it never depends on colour alone.
const RUN_MARKS: Record<RunStatus, { color: string; mark: string }> = {
  Success: { color: 'bg-[#22C55E]', mark: '' },
  Partial: { color: 'bg-[#F59E0B]', mark: 'P' },
  Failed: { color: 'bg-[#F87171]', mark: 'F' },
};

/** One square per fetch run: days across, times of day down. */
function FetchHistory({ theme }: { theme: Theme }) {
  const { panel, mutedText } = getAdminStyles(theme);
  const runs = PERFORMANCE_DAYS.flatMap((day) => day.runs);
  return (
    <section
      aria-labelledby="history-heading"
      className={`min-w-0 rounded-[14px] border p-4 sm:p-5 ${panel}`}
    >
      <h2 id="history-heading" className="text-[15px] font-bold">
        Fetch runs
      </h2>
      <p className={`text-[12px] ${mutedText}`}>Nov 26 to Dec 9</p>
      {/* `relative` keeps the hidden text inside the card. */}
      <table className="relative mt-3 w-full table-fixed border-separate border-spacing-0.5 text-[11px]">
        {/* Sets the label width; the hidden heading row cannot. */}
        <colgroup>
          <col className="w-16" />
        </colgroup>
        <thead className="sr-only">
          <tr>
            <th>Time</th>
            {PERFORMANCE_DAYS.map((day) => (
              <th key={day.label}>{day.label}</th>
            ))}
          </tr>
        </thead>
        <tbody>
          {SLOTS.map((slot, slotIndex) => (
            <tr key={slot}>
              <th className={`text-left font-medium ${mutedText}`}>{slot}</th>
              {PERFORMANCE_DAYS.map((day) => {
                const status = day.runs[slotIndex];
                return (
                  <td
                    key={day.label}
                    title={`${day.label}, ${slot.toLowerCase()}: ${status}`}
                    className={`h-6 rounded-[3px] text-center font-bold text-[#141122] ${RUN_MARKS[status].color}`}
                  >
                    <span aria-hidden="true">{RUN_MARKS[status].mark}</span>
                    <span className="sr-only">{status}</span>
                  </td>
                );
              })}
            </tr>
          ))}
        </tbody>
      </table>
      <ul className="mt-3 space-y-1.5 text-[12.5px]">
        {(Object.keys(RUN_MARKS) as RunStatus[]).map((status) => (
          <li key={status} className="flex items-center gap-2">
            <span
              aria-hidden="true"
              className={`flex h-4 w-4 items-center justify-center rounded-[3px] text-[10px] font-bold text-[#141122] ${RUN_MARKS[status].color}`}
            >
              {RUN_MARKS[status].mark}
            </span>
            {status}
            <strong className="ml-auto">{runs.filter((run) => run === status).length}</strong>
          </li>
        ))}
      </ul>
    </section>
  );
}
