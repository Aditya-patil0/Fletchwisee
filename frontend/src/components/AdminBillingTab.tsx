import { PLANS, type AdminUser } from '../data/adminData';
import { formatInr } from '../lib/chart';
import { getAdminStyles, type Theme } from '../lib/theme';

interface AdminBillingTabProps {
  theme: Theme;
  users: AdminUser[];
}

/** The plans and their limits. Read-only: billing is not built, so there is nothing to manage. */
export function AdminBillingTab({ theme, users }: AdminBillingTabProps) {
  const { panel, mutedText, divide } = getAdminStyles(theme);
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
      <div className="grid grid-cols-1 gap-3.5 md:grid-cols-3">
        {PLANS.map((plan) => {
          const rows = [
            ['Alerts a day', String(plan.maxAlertTimes)],
            ['Jobs per email', plan.maxJobsPerEmail === null ? 'All' : String(plan.maxJobsPerEmail)],
            ['On-demand alerts', plan.allowsOnDemand ? 'Yes' : 'No'],
            ['Users', String(users.filter((user) => user.plan === plan.code).length)],
          ];
          return (
            <section
              key={plan.code}
              aria-label={plan.name}
              className={`rounded-[14px] border p-4 sm:p-5 ${panel}`}
            >
              <h2 className="text-[15px] font-bold">{plan.name}</h2>
              <p className="mt-1">
                <span className="text-[24px] font-extrabold tracking-[-0.02em]">
                  {formatInr(plan.priceInr)}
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
