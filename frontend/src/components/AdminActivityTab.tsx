import { useEffect, useState } from 'react';
import { ChevronDown, Download, Loader2 } from 'lucide-react';
import { getActivity, type ActivityChange, type Page } from '../api/admin';
import { errorMessage } from '../api/client';
import { describeActivity } from '../lib/adminActivity';
import { downloadJson } from '../lib/download';
import { getAdminStyles, type Theme } from '../lib/theme';
import { formatTimeAgo } from '../lib/timeAgo';
import { FilterChips, Pagination } from './AdminControls';

interface AdminActivityTabProps {
  theme: Theme;
  onNotify: (message: string) => void;
}

// The chip, and the entity type the API filters on.
const FILTERS = { All: undefined, Companies: 'company', Roles: 'role', Users: 'user', 'Job APIs': 'job_api' } as const;
type Filter = keyof typeof FILTERS;

const PAGE_SIZE = 20;

/** A value of a snapshot as text. */
function show(value: unknown): string {
  if (value === null || value === undefined) return '—';
  if (Array.isArray(value)) return value.join(', ') || '—';
  if (typeof value === 'object') return JSON.stringify(value);
  return String(value);
}

/** A role saved with its rebuilt matches keeps the role under "role"; this lifts its fields up. */
function flatten(snapshot: Record<string, unknown> | null): Record<string, unknown> {
  if (!snapshot) return {};
  const { role, ...rest } = snapshot;
  return role !== null && typeof role === 'object'
    ? { ...(role as Record<string, unknown>), ...rest }
    : snapshot;
}

/** The fields that differ between before and after; all fields of an added or deleted thing. */
function changedFields(entry: ActivityChange): { field: string; before: string; after: string }[] {
  const before = flatten(entry.before);
  const after = flatten(entry.after);
  return [...new Set([...Object.keys(before), ...Object.keys(after)])]
    .map((field) => ({ field, before: show(before[field]), after: show(after[field]) }))
    .filter((row) => row.before !== row.after);
}

/** Every change made by an admin, newest first, a page at a time from the API. */
export function AdminActivityTab({ theme, onNotify }: AdminActivityTabProps) {
  const { panel, mutedText, button, divide } = getAdminStyles(theme);
  const [filter, setFilter] = useState<Filter>('All');
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<Page<ActivityChange> | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [openId, setOpenId] = useState<number | null>(null);

  useEffect(() => {
    let ignore = false;
    getActivity({ entityType: FILTERS[filter], page, pageSize: PAGE_SIZE }).then(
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

  const entries = result?.items ?? [];

  return (
    <>
      <div className="flex flex-wrap items-center gap-4">
        <h1 className="text-[20px] font-extrabold tracking-[-0.025em] sm:text-[23px]">
          Activity log
        </h1>
        <FilterChips<Filter>
          theme={theme}
          label="Filter activity"
          options={Object.keys(FILTERS) as Filter[]}
          value={filter}
          onChange={(value) => {
            setFilter(value);
            setPage(1);
          }}
        />
        <button
          type="button"
          disabled={entries.length === 0}
          onClick={() => {
            downloadJson(`fletchwisee-activity-page-${page}.json`, entries);
            onNotify('This page of the activity log is exported.');
          }}
          className={`inline-flex h-9 cursor-pointer items-center gap-1.5 rounded-[9px] border px-3 text-[12.5px] font-semibold disabled:cursor-default disabled:opacity-60 sm:ml-auto ${button}`}
        >
          <Download className="h-3.5 w-3.5" />
          Export this page
        </button>
      </div>

      {error && (
        <p role="alert" className="text-[13px] font-medium text-[#F87171]">
          {error}
        </p>
      )}

      <section
        aria-label="Activity"
        aria-busy={!result}
        className={`overflow-hidden rounded-[14px] border ${panel}`}
      >
        {!result && !error && (
          <Loader2
            role="status"
            aria-label="Loading activity"
            className="mx-auto my-10 h-5 w-5 animate-spin text-[#8B6BFF]"
          />
        )}
        <ul className={`divide-y px-4 sm:px-5 ${divide}`}>
          {entries.map((entry) => {
            const isOpen = openId === entry.id;
            const fields = isOpen ? changedFields(entry) : [];
            return (
              <li key={entry.id} className="py-3 text-[13px]">
                <button
                  type="button"
                  aria-expanded={isOpen}
                  onClick={() => setOpenId(isOpen ? null : entry.id)}
                  className="flex w-full cursor-pointer justify-between gap-3 text-left"
                >
                  <span className="min-w-0">
                    <span className="block font-medium break-words">{describeActivity(entry)}</span>
                    <span className={`text-[12px] ${mutedText}`}>
                      {entry.actor ?? 'A deleted admin'}
                    </span>
                  </span>
                  <span className={`flex shrink-0 items-start gap-1.5 text-[12px] ${mutedText}`}>
                    <time dateTime={entry.at} title={new Date(entry.at).toLocaleString('en-IN')}>
                      {formatTimeAgo(entry.at)}
                    </time>
                    <ChevronDown
                      aria-hidden="true"
                      className={`h-4 w-4 transition-transform ${isOpen ? 'rotate-180' : ''}`}
                    />
                  </span>
                </button>
                {isOpen && (
                  <div className="mt-2 overflow-x-auto">
                    {fields.length === 0 ? (
                      <p className={`text-[12px] ${mutedText}`}>No field changed.</p>
                    ) : (
                      <table className="w-full text-left text-[12px]">
                        <thead className={mutedText}>
                          <tr>
                            <th className="py-1 pr-3 font-semibold">Field</th>
                            <th className="py-1 pr-3 font-semibold">Before</th>
                            <th className="py-1 font-semibold">After</th>
                          </tr>
                        </thead>
                        <tbody>
                          {fields.map((row) => (
                            <tr key={row.field}>
                              <td className="py-1 pr-3 font-medium">{row.field}</td>
                              <td className="py-1 pr-3 break-all">{row.before}</td>
                              <td className="py-1 break-all">{row.after}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    )}
                  </div>
                )}
              </li>
            );
          })}
        </ul>
        {result && entries.length === 0 && (
          <p className={`px-4 py-10 text-center text-[13px] ${mutedText}`}>No changes yet.</p>
        )}
        <Pagination
          theme={theme}
          noun="changes"
          page={page}
          pageSize={PAGE_SIZE}
          total={result?.total ?? 0}
          onChange={setPage}
        />
      </section>
    </>
  );
}
