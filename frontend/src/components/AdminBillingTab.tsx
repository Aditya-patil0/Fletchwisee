import { useEffect, useState } from 'react';
import { Loader2 } from 'lucide-react';
import { getHealth, getPaymentSplit, getPayments, type Page, type Payment, type PaymentSplit } from '../api/admin';
import { errorMessage } from '../api/client';
import { usePlans } from '../data/plans';
import { formatInr } from '../lib/chart';
import { getAdminStyles, type Theme } from '../lib/theme';
import { FilterChips, Pagination } from './AdminControls';

interface AdminBillingTabProps {
  theme: Theme;
}

// The chip, and the payment status the API filters on.
const FILTERS = { All: undefined, Captured: 'captured', 'To review': 'review' } as const;
type Filter = keyof typeof FILTERS;

const PAGE_SIZE = 20;

/** An amount in paise as rupees, with paise only when there are some. */
function formatPaise(paise: number): string {
  return paise % 100 === 0 ? formatInr(paise / 100) : `₹${(paise / 100).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`;
}

/** The plans with their limits and users, and every payment Razorpay reported. Read-only. */
export function AdminBillingTab({ theme }: AdminBillingTabProps) {
  const plans = usePlans();
  const { panel, mutedText, divide } = getAdminStyles(theme);
  // The number of users on each plan comes with the health report.
  const [usersByPlan, setUsersByPlan] = useState<Record<string, number> | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let ignore = false;
    getHealth(1).then(
      (health) => !ignore && setUsersByPlan(health.usersByPlan),
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, []);

  return (
    <>
      <div>
        <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">
          Plans &amp; billing
        </h1>
        <p className={`mt-1 text-[12.5px] ${mutedText}`}>
          Users pay for Pro and Premium through Razorpay. A payment that could not be applied to a
          plan is marked to review.
        </p>
      </div>
      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}
      <div className="grid grid-cols-1 gap-3.5 md:grid-cols-3">
        {Object.values(plans).map(({ id, name, limits }) => {
          const rows = [
            ['Alerts a day', String(limits.alertsPerDay)],
            ['Jobs per email', limits.jobsPerEmail === null ? 'All' : String(limits.jobsPerEmail)],
            ['On-demand alerts', limits.onDemand ? 'Yes' : 'No'],
            ['Users', usersByPlan ? String(usersByPlan[id] ?? 0) : '…'],
          ];
          return (
            <section
              key={id}
              aria-label={name}
              className={`rounded-[14px] border p-4 sm:p-5 ${panel}`}
            >
              <h2 className="text-[15px] font-bold">{name}</h2>
              <p className="mt-1">
                <span className="text-[24px] font-extrabold tracking-[-0.02em]">
                  {formatInr(limits.priceInr)}
                </span>{' '}
                <span className={`text-[12.5px] ${mutedText}`}>a month</span>
              </p>
              <dl className={`mt-3 divide-y text-[12.5px] ${divide}`}>
                {rows.map(([label, value]) => (
                  <div key={label} className="flex justify-between gap-3 py-2">
                    <dt className={mutedText}>{label}</dt>
                    <dd className="font-semibold">{value}</dd>
                  </div>
                ))}
              </dl>
            </section>
          );
        })}
      </div>
      <PaymentSplitCard theme={theme} />
      <Payments theme={theme} />
    </>
  );
}

/** For each plan and period: the GST in the price, Razorpay's fee, and what the business keeps. */
function PaymentSplitCard({ theme }: { theme: Theme }) {
  const { panel, mutedText, divide, divider } = getAdminStyles(theme);
  const [split, setSplit] = useState<PaymentSplit | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let ignore = false;
    getPaymentSplit().then(
      (loaded) => !ignore && setSplit(loaded),
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, []);

  const head = `px-2 py-2 text-right text-[11px] font-bold tracking-[0.05em] uppercase ${mutedText}`;
  const cell = 'px-2 py-2.5 text-right tabular-nums';
  return (
    <section aria-labelledby="split-heading" className={`rounded-[14px] border p-4 sm:p-5 ${panel}`}>
      <h2 id="split-heading" className="text-[15px] font-bold">
        Where each payment goes
      </h2>
      <p className={`mt-1 text-[12.5px] ${mutedText}`}>
        Prices include 18% GST. You keep the value before tax, less Razorpay&apos;s fee.
      </p>
      {error && (
        <p role="alert" className="mt-3 text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}
      {split && (
        <>
          <div className="mt-3 overflow-x-auto">
            <table className="w-full min-w-[640px] text-[13px]">
              <thead className={`border-b ${divider}`}>
                <tr>
                  <th className={`${head} text-left`}>Plan</th>
                  <th className={head}>User pays</th>
                  <th className={head}>Taxable value</th>
                  <th className={head}>CGST 9%</th>
                  <th className={head}>SGST 9%</th>
                  <th className={head}>Razorpay fee</th>
                  <th className={head}>You keep</th>
                </tr>
              </thead>
              <tbody className={`divide-y ${divide}`}>
                {split.rows.map((row) => (
                  <tr key={`${row.plan}-${row.period}`}>
                    <td className="px-2 py-2.5 font-semibold">
                      {row.plan}, {row.period}
                    </td>
                    <td className={cell}>{formatPaise(row.pricePaise)}</td>
                    <td className={cell}>{formatPaise(row.taxablePaise)}</td>
                    <td className={`${cell} ${mutedText}`}>{formatPaise(row.cgstPaise)}</td>
                    <td className={`${cell} ${mutedText}`}>{formatPaise(row.sgstPaise)}</td>
                    <td className={`${cell} ${mutedText}`}>{formatPaise(row.feePaise)}</td>
                    <td className={`${cell} font-bold`}>{formatPaise(row.keepPaise)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <ul className={`mt-3 list-disc space-y-1 pl-5 text-[12px] ${mutedText}`}>
            <li>
              {split.gstCharged
                ? 'GST is on: receipts show CGST and SGST, or IGST for buyers in other states.'
                : 'GST is charged only once the business has a GSTIN (Billing__Gstin). Check with your CA. Until then these columns show what it would be.'}
            </li>
            <li>Razorpay also adds GST on its fee, and the fee is often a percentage. Check the rate in the Razorpay dashboard.</li>
            <li>A yearly plan costs {split.yearlyPriceMonths} months, and pays Razorpay&apos;s fee once instead of twelve times.</li>
          </ul>
        </>
      )}
    </section>
  );
}

/** The payments, newest first, a page at a time from the API. */
function Payments({ theme }: { theme: Theme }) {
  const { panel, mutedText, divide } = getAdminStyles(theme);
  const [filter, setFilter] = useState<Filter>('All');
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<Page<Payment> | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let ignore = false;
    getPayments({ status: FILTERS[filter], page, pageSize: PAGE_SIZE }).then(
      (loaded) => {
        if (ignore) return;
        setResult(loaded);
        setError(null);
      },
      (reason) => !ignore && setError(errorMessage(reason))
    );
    return () => {
      ignore = true;
    };
  }, [filter, page]);

  const payments = result?.items ?? [];

  return (
    <>
      <div className="flex flex-wrap items-center gap-4">
        <h2 className="text-[16px] font-bold">Payments</h2>
        <FilterChips<Filter>
          theme={theme}
          label="Filter payments"
          options={Object.keys(FILTERS) as Filter[]}
          value={filter}
          onChange={(value) => {
            setFilter(value);
            setPage(1);
          }}
        />
      </div>
      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}
      <section
        aria-label="Payments"
        aria-busy={!result}
        className={`overflow-hidden rounded-[14px] border ${panel}`}
      >
        {!result && !error && (
          <Loader2
            role="status"
            aria-label="Loading payments"
            className="mx-auto my-10 h-5 w-5 animate-spin text-[#8B6BFF]"
          />
        )}
        {result && payments.length === 0 && (
          <p className={`px-5 py-8 text-center text-[13px] ${mutedText}`}>No payments yet.</p>
        )}
        <ul className={`divide-y px-4 sm:px-5 ${divide}`}>
          {payments.map((payment) => (
            <li key={payment.id} className="flex justify-between gap-3 py-3 text-[13px]">
              <span className="min-w-0">
                <span className="block font-medium break-words">
                  {payment.user ?? 'Not matched to a user'}
                  {payment.status === 'review' && (
                    <span className="ml-2 rounded-full bg-[#F59E0B]/15 px-2 py-0.5 text-[11px] font-semibold text-[#F59E0B]">
                      To review
                    </span>
                  )}
                </span>
                <span className={`block text-[12px] break-all ${mutedText}`}>
                  {[
                    payment.email,
                    payment.plan && `${payment.plan} plan`,
                    payment.providerPaymentId,
                  ]
                    .filter(Boolean)
                    .join(' · ')}
                </span>
              </span>
              <span className="flex shrink-0 flex-col items-end gap-0.5">
                <span className="font-semibold tabular-nums">
                  {formatPaise(payment.amountPaise)}
                </span>
                <time
                  dateTime={payment.at}
                  className={`text-[12px] ${mutedText}`}
                  title={new Date(payment.at).toLocaleString('en-IN')}
                >
                  {new Date(payment.at).toLocaleDateString('en-IN', {
                    day: 'numeric',
                    month: 'short',
                    year: 'numeric',
                  })}
                </time>
              </span>
            </li>
          ))}
        </ul>
        {result && result.total > 0 && (
          <Pagination
            theme={theme}
            noun="payments"
            page={page}
            pageSize={PAGE_SIZE}
            total={result.total}
            onChange={setPage}
          />
        )}
      </section>
    </>
  );
}
