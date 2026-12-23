import { Bookmark, MapPin } from 'lucide-react';
import type { DashboardJob } from '../data/dashboardJobs';
import type { Theme } from '../lib/theme';
import { CompanyLogo } from './CompanyLogo';

interface JobCardProps {
  job: DashboardJob;
  theme: Theme;
  onOpen: () => void;
  onToggleSaved: () => void;
  onToggleApplied: () => void;
}

/** One job in the dashboard lists. A click anywhere on the card opens the details. */
export function JobCard({ job, theme, onOpen, onToggleSaved, onToggleApplied }: JobCardProps) {
  const { isSaved, isApplied } = job;
  const isLight = theme === 'light';
  const muted = isLight ? 'text-[#5E5878]' : 'text-[#A79FBE]';
  const outline = isLight
    ? 'border-[#E2DDF6] text-[#2F2A47] hover:bg-[#F5F2FE]'
    : 'border-white/[0.12] text-[#EDE9FE] hover:bg-white/[0.06]';

  return (
    <article
      aria-label={`${job.title} at ${job.company}`}
      className={`relative flex min-w-0 flex-col gap-3 rounded-[16px] border p-4 transition-colors duration-150 ${
        isLight
          ? 'border-[#E2DDF6] bg-white/90 shadow-[0_8px_24px_-16px_rgba(67,56,202,0.22)] hover:border-[#B9AFF4]'
          : 'border-white/[0.08] bg-[#1C122E]/78 shadow-[inset_0_1px_0_rgba(255,255,255,0.05),0_12px_30px_-20px_rgba(0,0,0,0.7)] hover:border-[#A78BFA]/50'
      }`}
    >
      <div className="flex items-center gap-3">
        <CompanyLogo domain={job.logoDomain} company={job.company} monogram={job.monogram} theme={theme} />
        <div className="min-w-0 flex-1">
          <button
            type="button"
            onClick={onOpen}
            className={`block w-full cursor-pointer truncate text-left text-[15px] font-bold tracking-[-0.01em] after:absolute after:inset-0 after:rounded-[16px] focus-visible:outline-none focus-visible:after:ring-2 focus-visible:after:ring-[#8B5CF6] ${
              isLight ? 'text-[#141122]' : 'text-white'
            }`}
          >
            {job.title}
          </button>
          <p className={`mt-0.5 truncate text-[12.5px] ${muted}`}>{job.company}</p>
        </div>
        <button
          type="button"
          aria-label="Save job"
          aria-pressed={isSaved}
          onClick={onToggleSaved}
          className={`relative z-10 flex h-8 w-8 shrink-0 cursor-pointer items-center justify-center rounded-[9px] border transition-colors ${
            isSaved
              ? isLight
                ? 'border-[#C4B5FD] bg-[#F3F0FF] text-[#6D28D9]'
                : 'border-[#A78BFA]/45 bg-[#7C5CFF]/15 text-[#C4B5FD]'
              : outline
          }`}
        >
          <Bookmark className={`h-3.5 w-3.5 ${isSaved ? 'fill-current' : ''}`} />
        </button>
      </div>

      <div className={`flex min-w-0 flex-wrap items-center gap-x-2 gap-y-1 text-[12px] ${muted}`}>
        <span
          className={`inline-flex max-w-full items-center gap-1.5 rounded-[8px] px-2.5 py-1 text-[12.5px] font-bold ${
            isLight ? 'bg-[#F1ECFF] text-[#3B2A7A]' : 'bg-[#A78BFA]/[0.14] text-[#F5F3FF]'
          }`}
        >
          <MapPin aria-hidden="true" className={`h-3.5 w-3.5 shrink-0 ${isLight ? 'text-[#7C3AED]' : 'text-[#C4B5FD]'}`} />
          <span className="truncate">{job.city}</span>
        </span>
        {job.workMode && <span>{job.workMode === 'Onsite' ? 'On-site' : job.workMode}</span>}
        <span aria-hidden="true">·</span>
        <span className="tabular-nums">{job.postedAgo}</span>
      </div>

      <div
        className={`mt-auto flex items-center gap-2.5 border-t pt-3 ${
          isLight ? 'border-[#EFEBFD]' : 'border-white/[0.06]'
        }`}
      >
        <div className="flex min-w-0 flex-1 items-center gap-2">
          {job.matchScore !== undefined ? (
            <>
              <span className={`text-[12.5px] font-bold tabular-nums ${isLight ? 'text-[#5B21B6]' : 'text-[#DDD6FE]'}`}>
                {job.matchScore}% match
              </span>
              <span
                aria-hidden="true"
                className={`h-1 w-full max-w-[90px] overflow-hidden rounded-full ${isLight ? 'bg-[#ECE8FA]' : 'bg-white/[0.08]'}`}
              >
                <span className="block h-1 rounded-full bg-[#8B5CF6]" style={{ width: `${job.matchScore}%` }} />
              </span>
            </>
          ) : (
            <span
              className={`text-[12.5px] font-semibold ${
                job.isMatch ? (isLight ? 'text-[#5B21B6]' : 'text-[#DDD6FE]') : muted
              }`}
            >
              {job.isMatch ? 'Matches you' : 'Beyond your search'}
            </span>
          )}
        </div>
        <button
          type="button"
          aria-pressed={isApplied}
          onClick={onToggleApplied}
          className={`relative z-10 inline-flex h-8 shrink-0 cursor-pointer items-center justify-center rounded-[9px] border px-3 text-[12px] font-semibold whitespace-nowrap transition-colors ${
            isApplied
              ? isLight
                ? 'border-[#C4B5FD] text-[#6D28D9]'
                : 'border-[#A78BFA]/45 text-[#C4B5FD]'
              : outline
          }`}
        >
          {isApplied ? 'Applied' : 'Mark applied'}
        </button>
      </div>
    </article>
  );
}
