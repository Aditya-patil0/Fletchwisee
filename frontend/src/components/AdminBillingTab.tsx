import { useEffect, useState } from 'react';
import { getHealth } from '../api/admin';
import { errorMessage } from '../api/client';
import { PLANS } from '../data/plans';
import { formatInr } from '../lib/chart';
import { getAdminStyles, type Theme } from '../lib/theme';

interface AdminBillingTabProps {
  theme: Theme;
}

/** The plans and their limits. Read-only: billing is not built, so there is nothing to manage. */
export function AdminBillingTab({ theme }: AdminBillingTabProps) {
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
          Billing is coming soon. Users cannot buy Pro or Premium yet, and no payments are taken.
        </p>
      </div>
      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}
      <div className="grid grid-cols-1 gap-3.5 md:grid-cols-3">
        {Object.values(PLANS).map(({ id, name, limits }) => {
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
    </>
  );
}
