import { useState } from 'react';
import { Download } from 'lucide-react';
import type { AdminActivity } from '../data/adminData';
import { downloadJson } from '../lib/download';
import { getPageRange } from '../lib/pagination';
import { getAdminStyles, type Theme } from '../lib/theme';
import { FilterChips, Pagination } from './AdminControls';

interface AdminActivityTabProps {
  theme: Theme;
  /** Newest first. */
  activity: AdminActivity[];
  onNotify: (message: string) => void;
}

const FILTERS = ['All', 'Catalog', 'Users'] as const;
type Filter = (typeof FILTERS)[number];

const PAGE_SIZE = 10;

/** Every change made by an admin. */
export function AdminActivityTab({ theme, activity, onNotify }: AdminActivityTabProps) {
  const { panel, mutedText, button, divide } = getAdminStyles(theme);
  const [filter, setFilter] = useState<Filter>('All');
  const [page, setPage] = useState(1);

  const matches = activity.filter((entry) => filter === 'All' || entry.category === filter);
  const { start } = getPageRange(page, PAGE_SIZE, matches.length);

  return (
    <>
      <div className="flex flex-wrap items-center gap-4">
        <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">
          Activity log
        </h1>
        <FilterChips<Filter>
          theme={theme}
          label="Filter activity"
          options={FILTERS}
          value={filter}
          onChange={(value) => {
            setFilter(value);
            setPage(1);
          }}
        />
        <button
          type="button"
          onClick={() => {
            // Exports what the filter shows, from every page.
            downloadJson('fletchwise-activity-sample.json', matches);
            onNotify('Activity log exported.');
          }}
          className={`inline-flex h-9 cursor-pointer items-center gap-1.5 rounded-[9px] border px-3 text-[12.5px] font-semibold sm:ml-auto ${button}`}
        >
          <Download className="h-3.5 w-3.5" />
          Export JSON
        </button>
      </div>

      <section aria-label="Activity" className={`overflow-hidden rounded-[14px] border ${panel}`}>
        <ul className={`divide-y px-4 sm:px-5 ${divide}`}>
          {matches.slice(start, start + PAGE_SIZE).map((entry) => (
            <li key={entry.id} className="flex justify-between gap-3 py-3 text-[13px]">
              <span className="min-w-0">
                <span className="block font-medium break-words">{entry.message}</span>
                <span className={`text-[12px] ${mutedText}`}>{entry.category}</span>
              </span>
              <span className={`shrink-0 text-[12px] ${mutedText}`}>{entry.time}</span>
            </li>
          ))}
        </ul>
        {matches.length === 0 && (
          <p className={`px-4 py-10 text-center text-[13px] ${mutedText}`}>No changes yet.</p>
        )}
        <Pagination
          theme={theme}
          noun="changes"
          page={page}
          pageSize={PAGE_SIZE}
          total={matches.length}
          onChange={setPage}
        />
      </section>
    </>
  );
}
