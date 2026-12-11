import { ChevronDown } from 'lucide-react';
import { DASHBOARD_JOBS, JOB_CATEGORIES } from '../data/dashboardJobs';
import type { JobFilters } from '../lib/jobFilters';
import type { Theme } from '../lib/theme';

interface JobFilterBarProps {
  theme: Theme;
  filters: JobFilters;
  onChange: (changes: Partial<JobFilters>) => void;
}

// Menus offer only values that at least one job has.
const CITIES = [...new Set(DASHBOARD_JOBS.map((job) => job.city))];
const WORK_MODES = [...new Set(DASHBOARD_JOBS.map((job) => job.workMode))];
const EXPERIENCE = [...new Set(DASHBOARD_JOBS.map((job) => job.experience))];

interface FilterSelectProps {
  label: string;
  placeholder: string;
  value: string;
  options: readonly string[];
  theme: Theme;
  onChange: (value: string) => void;
}

function FilterSelect({ label, placeholder, value, options, theme, onChange }: FilterSelectProps) {
  return (
    <div className="relative">
      <select
        aria-label={label}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        className={`h-[32px] cursor-pointer appearance-none rounded-[9px] border pl-3 pr-7 text-[12px] font-semibold transition-colors focus:outline-none focus:ring-2 focus:ring-[#5B45F5] ${
          theme === 'light'
            ? 'border-[#DFDAFA] bg-white text-[#2E2945] hover:border-[#B9AFF4]'
            : 'border-white/[0.11] bg-[#1D1330] text-[#D8D1EA] hover:border-white/25'
        }`}
      >
        <option value="All">{placeholder}</option>
        {options.map((option) => (
          <option key={option} value={option}>
            {option}
          </option>
        ))}
      </select>
      <ChevronDown
        aria-hidden="true"
        className="pointer-events-none absolute right-2 top-1/2 h-3.5 w-3.5 -translate-y-1/2 opacity-70"
      />
    </div>
  );
}

/** Category buttons, and menus for city, work mode and experience. */
export function JobFilterBar({ theme, filters, onChange }: JobFilterBarProps) {
  const idleClass =
    theme === 'light'
      ? 'border-[#DFDAFA] bg-white/85 text-[#4E486B] hover:border-[#B9AFF4] hover:text-[#141122]'
      : 'border-white/[0.11] bg-[#1C1230]/80 text-[#C1B8D6] hover:border-white/25 hover:text-white';

  return (
    <div className="flex flex-wrap items-center justify-between gap-2.5">
      <div role="group" aria-label="Filter by category" className="flex flex-wrap items-center gap-1.5">
        {JOB_CATEGORIES.map((category) => {
          const active = filters.category === category;
          return (
            <button
              key={category}
              type="button"
              aria-pressed={active}
              onClick={() => onChange({ category })}
              className={`h-[32px] cursor-pointer rounded-full border px-3 text-[12px] font-semibold transition-all duration-100 whitespace-nowrap ${
                active
                  ? 'border-[#2563EB] bg-[#2563EB] text-white shadow-[0_3px_12px_rgba(37,99,235,0.45)]'
                  : idleClass
              }`}
            >
              {category}
            </button>
          );
        })}
      </div>

      <div className="flex flex-wrap items-center gap-2">
        <FilterSelect
          label="Filter by location"
          placeholder="Location"
          value={filters.city}
          options={CITIES}
          theme={theme}
          onChange={(city) => onChange({ city })}
        />
        <FilterSelect
          label="Filter by work mode"
          placeholder="Work mode"
          value={filters.workMode}
          options={WORK_MODES}
          theme={theme}
          onChange={(workMode) => onChange({ workMode })}
        />
        <FilterSelect
          label="Filter by experience"
          placeholder="Experience"
          value={filters.experience}
          options={EXPERIENCE}
          theme={theme}
          onChange={(experience) => onChange({ experience })}
        />
      </div>
    </div>
  );
}
