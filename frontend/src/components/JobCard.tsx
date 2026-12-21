import { Bookmark } from 'lucide-react';
import type { DashboardJob } from '../data/dashboardJobs';
import type { Theme } from '../lib/theme';
import type { WorkMode } from './JobPreferencesStep';

interface JobCardProps {
  job: DashboardJob;
  theme: Theme;
  onOpen: () => void;
  onToggleSaved: () => void;
  onToggleApplied: () => void;
}

// Matches at or above this score are shown in green, others in amber.
const STRONG_MATCH = 80;

function getWorkModeClass(mode: WorkMode, isLight: boolean): string {
  if (mode === 'Hybrid') {
    return isLight ? 'bg-[#EDE9FE] text-[#6D28D9]' : 'bg-[#3A225C] text-[#C4B5FD]';
  }
  if (mode === 'Remote') {
    return isLight ? 'bg-[#DBEAFE] text-[#1D4ED8]' : 'bg-[#17305B] text-[#93C5FD]';
  }
  return isLight ? 'bg-[#FFEDD5] text-[#C2410C]' : 'bg-[#462514] text-[#FDBA74]';
}

function getScoreClass(score: number, isLight: boolean): string {
  if (score >= STRONG_MATCH) {
    return isLight
      ? 'border-[#86EFAC] bg-[#DCFCE7] text-[#15803D]'
      : 'border-[#22C55E]/35 bg-[#0F3524] text-[#4ADE80]';
  }
  return isLight
    ? 'border-[#FCD34D] bg-[#FEF3C7] text-[#B45309]'
    : 'border-[#F59E0B]/35 bg-[#3D250E] text-[#FBBF24]';
}

function getFitClass(isMatch: boolean, isLight: boolean): string {
  if (isMatch) {
    return isLight
      ? 'border-[#86EFAC] bg-[#DCFCE7] text-[#15803D]'
      : 'border-[#22C55E]/35 bg-[#0F3524] text-[#4ADE80]';
  }
  return isLight
    ? 'border-[#D9D3F2] bg-[#F4F1FD] text-[#5E5878]'
    : 'border-white/[0.14] bg-white/[0.06] text-[#C5BDD9]';
}

function getSaveClass(isSaved: boolean, isLight: boolean): string {
  if (isSaved) {
    return isLight
      ? 'border-[#C7D2FE] bg-[#EEF2FF] text-[#4F46E5]'
      : 'border-[#7C5CFF]/50 bg-[#7C5CFF]/20 text-[#C4B5FD]';
  }
  return isLight
    ? 'border-[#E5E0F8] text-[#6F688C] hover:bg-[#F4F1FD]'
    : 'border-white/[0.09] text-[#9A91B4] hover:bg-white/[0.07] hover:text-white';
}

/** One job in the dashboard lists. The title opens the details. */
export function JobCard({
  job,
  theme,
  onOpen,
  onToggleSaved,
  onToggleApplied,
}: JobCardProps) {
  const { isSaved, isApplied } = job;
  const isLight = theme === 'light';
  const appliedClass = isLight ? 'bg-[#DCFCE7] text-[#15803D]' : 'bg-[#143D2C] text-[#4ADE80]';

  return (
    <article
      aria-label={`${job.title} at ${job.company}`}
      className={`flex min-w-0 flex-col justify-between rounded-[14px] border p-4 backdrop-blur-sm transition-all duration-120 ${
        isLight
          ? 'border-[#DFDAFA] bg-white/90 hover:border-[#B9AFF4] shadow-[0_8px_24px_-16px_rgba(67,56,202,0.22)]'
          : 'border-white/[0.09] bg-[#1E1432]/82 hover:border-[#7C5CFF]/45'
      }`}
    >
      <div>
        <div className="flex items-center justify-between gap-2">
          <span
            aria-hidden="true"
            className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-[10px] text-[12px] font-bold tracking-wide ${
              isLight ? 'bg-[#EFEBFD] text-[#4338CA]' : 'bg-white/[0.09] text-[#E6E0F5]'
            }`}
          >
            {job.monogram}
          </span>
          {job.matchScore === undefined ? (
            <span
              className={`inline-flex items-center rounded-full border px-2.5 py-[3px] text-[11px] font-semibold whitespace-nowrap ${getFitClass(job.isMatch, isLight)}`}
            >
              {job.isMatch ? 'Matches you' : 'Beyond your search'}
            </span>
          ) : (
            <span
              className={`inline-flex items-center rounded-full border px-2.5 py-[3px] text-[11px] font-semibold tabular-nums whitespace-nowrap ${getScoreClass(job.matchScore, isLight)}`}
            >
              {job.matchScore}% match
            </span>
          )}
        </div>

        <button
          type="button"
          onClick={onOpen}
          className={`mt-2.5 block w-full cursor-pointer truncate text-left text-[14.5px] font-bold tracking-[-0.01em] transition-colors ${
            isLight ? 'text-[#141122] hover:text-[#4F46E5]' : 'text-white hover:text-[#A594FF]'
          }`}
        >
          {job.title}
        </button>
        <p className={`mt-0.5 truncate text-[12.5px] ${isLight ? 'text-[#5E5878]' : 'text-[#9F96B8]'}`}>
          {job.company}
        </p>

        <div className="mt-2.5 flex items-center gap-2 text-[12px]">
          <span className={`min-w-0 truncate ${isLight ? 'text-[#4D4768]' : 'text-[#C5BDD9]'}`}>
            {job.city}
          </span>
          {job.workMode && (
            <span
              className={`shrink-0 rounded-[6px] px-2 py-[2px] text-[11px] font-semibold ${getWorkModeClass(job.workMode, isLight)}`}
            >
              {job.workMode}
            </span>
          )}
        </div>
      </div>

      <div
        className={`mt-3.5 flex items-center justify-between gap-2 border-t pt-3 ${
          isLight ? 'border-[#EFEBFD]' : 'border-white/[0.07]'
        }`}
      >
        <span className={`text-[11.5px] tabular-nums ${isLight ? 'text-[#746E91]' : 'text-[#9A91B4]'}`}>
          {job.postedAgo}
        </span>

        <div className="flex items-center gap-1.5">
          <button
            type="button"
            aria-pressed={isApplied}
            onClick={onToggleApplied}
            className={`inline-flex h-[30px] cursor-pointer items-center justify-center rounded-[8px] px-3 text-[12px] font-semibold transition-all duration-120 active:scale-[0.97] whitespace-nowrap ${
              isApplied
                ? appliedClass
                : 'bg-[#2563EB] text-white shadow-[0_3px_10px_rgba(37,99,235,0.4)] hover:bg-[#1D4ED8]'
            }`}
          >
            {isApplied ? 'Applied' : 'Mark applied'}
          </button>
          <button
            type="button"
            aria-label="Save job"
            aria-pressed={isSaved}
            onClick={onToggleSaved}
            className={`flex h-[30px] w-[30px] cursor-pointer items-center justify-center rounded-[8px] border transition-colors ${getSaveClass(isSaved, isLight)}`}
          >
            <Bookmark className={`h-3.5 w-3.5 ${isSaved ? 'fill-current' : ''}`} />
          </button>
        </div>
      </div>
    </article>
  );
}
