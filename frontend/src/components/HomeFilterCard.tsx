import { useMemo } from 'react';
import { ChevronDown, SlidersHorizontal } from 'lucide-react';
import type { DashboardJob } from '../data/dashboardJobs';
import { hasActiveFilters, NO_FILTERS, type JobFilters } from '../lib/jobFilters';
import type { Theme } from '../lib/theme';

interface HomeFilterCardProps {
  theme: Theme;
  jobs: DashboardJob[];
  filters: JobFilters;
  onChange: (changes: Partial<JobFilters>) => void;
}

const WORK_MODES = [
  { value: 'All', label: 'All' },
  { value: 'Onsite', label: 'On-site' },
  { value: 'Hybrid', label: 'Hybrid' },
  { value: 'Remote', label: 'Remote' },
];

const POSTED = [
  { value: 'All', label: 'Any time' },
  { value: '24h', label: '24 h' },
  { value: '48h', label: '48 h' },
  { value: '7d', label: '7 days' },
];

const SORTS = [
  { value: 'match', label: 'Best match' },
  { value: 'newest', label: 'Newest' },
] as const;

const unique = (values: (string | undefined)[]) =>
  [...new Set(values.filter((value): value is string => !!value))].sort((a, b) => a.localeCompare(b));

/** The home page filters: work mode, how recent, order, company type and location. */
export function HomeFilterCard({ theme, jobs, filters, onChange }: HomeFilterCardProps) {
  const isLight = theme === 'light';
  const options = useMemo(
    () => ({ categories: unique(jobs.map((job) => job.category)), cities: unique(jobs.map((job) => job.city)) }),
    [jobs]
  );
  const muted = isLight ? 'text-[#5E5878]' : 'text-[#A79FBE]';
  const chip = (active: boolean) =>
    `h-[30px] cursor-pointer rounded-[8px] border px-2.5 text-[12px] font-semibold whitespace-nowrap transition-colors ${
      active
        ? isLight
          ? 'border-[#8B5CF6] bg-[#F1ECFF] text-[#4C1D95]'
          : 'border-[#A78BFA]/60 bg-[#7C5CFF]/[0.22] text-white'
        : isLight
          ? 'border-[#E2DDF6] bg-white text-[#4E486B] hover:border-[#B9AFF4]'
          : 'border-white/[0.1] bg-white/[0.03] text-[#C9C1DC] hover:border-white/25'
    }`;
  const select = `h-[34px] w-full cursor-pointer appearance-none rounded-[9px] border pl-3 pr-8 text-[12.5px] font-semibold focus:outline-none focus:ring-2 focus:ring-[#8B5CF6] ${
    isLight ? 'border-[#E2DDF6] bg-white text-[#2E2945]' : 'border-white/[0.1] bg-[#160D28] text-[#E6E0F5]'
  }`;

  const group = (label: string, items: readonly { value: string; label: string }[], value: string, key: keyof JobFilters) => (
    <div role="group" aria-label={label} className="flex flex-col gap-1.5">
      <span className={`text-[11px] font-bold tracking-[0.06em] uppercase ${muted}`}>{label}</span>
      <div className="flex flex-wrap gap-1.5">
        {items.map((item) => (
          <button
            key={item.value}
            type="button"
            aria-pressed={value === item.value}
            onClick={() => onChange({ [key]: item.value })}
            className={chip(value === item.value)}
          >
            {item.label}
          </button>
        ))}
      </div>
    </div>
  );

  const menu = (label: string, value: string, placeholder: string, values: string[], key: 'category' | 'city') => (
    <label className="flex flex-col gap-1.5">
      <span className={`text-[11px] font-bold tracking-[0.06em] uppercase ${muted}`}>{label}</span>
      <span className="relative">
        <select value={value} onChange={(e) => onChange({ [key]: e.target.value })} className={select}>
          <option value="All">{placeholder}</option>
          {values.map((option) => (
            <option key={option} value={option}>
              {option}
            </option>
          ))}
        </select>
        <ChevronDown
          aria-hidden="true"
          className="pointer-events-none absolute right-2.5 top-1/2 h-3.5 w-3.5 -translate-y-1/2 opacity-70"
        />
      </span>
    </label>
  );

  return (
    <section
      aria-labelledby="home-filters-heading"
      className={`flex flex-col gap-3.5 rounded-[16px] border p-4 backdrop-blur-sm ${
        isLight
          ? 'border-[#E2DDF6] bg-white/90 shadow-[0_8px_24px_-16px_rgba(67,56,202,0.22)]'
          : 'border-white/[0.08] bg-[#1C122E]/78 shadow-[inset_0_1px_0_rgba(255,255,255,0.05),0_12px_30px_-20px_rgba(0,0,0,0.7)]'
      }`}
    >
      <div className="flex items-center justify-between gap-2">
        <h2 id="home-filters-heading" className="flex items-center gap-2 text-[13.5px] font-bold">
          <SlidersHorizontal aria-hidden="true" className={`h-4 w-4 ${isLight ? 'text-[#7C3AED]' : 'text-[#C4B5FD]'}`} />
          Filter jobs
        </h2>
        {hasActiveFilters({ ...filters, search: '' }) && (
          <button
            type="button"
            onClick={() => onChange({ ...NO_FILTERS, search: filters.search })}
            className={`cursor-pointer text-[12px] font-semibold hover:underline ${isLight ? 'text-[#4F46E5]' : 'text-[#A594FF]'}`}
          >
            Clear
          </button>
        )}
      </div>
      {group('Work mode', WORK_MODES, filters.workMode, 'workMode')}
      {group('Posted', POSTED, filters.posted, 'posted')}
      {group('Sort by', SORTS, filters.sort, 'sort')}
      {menu('Company type', filters.category, 'All company types', options.categories, 'category')}
      {menu('Location', filters.city, 'All locations', options.cities, 'city')}
    </section>
  );
}
