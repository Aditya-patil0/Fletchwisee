import { Bookmark, CheckCircle2, ExternalLink, X } from 'lucide-react';
import type { DashboardJob } from '../data/dashboardJobs';
import { Dialog } from './Dialog';

interface JobDetailsModalProps {
  job: DashboardJob;
  onToggleSaved: () => void;
  onToggleApplied: () => void;
  onClose: () => void;
}

/** Job details. Closes with the close button, Escape, or a click outside. */
export function JobDetailsModal({
  job,
  onToggleSaved,
  onToggleApplied,
  onClose,
}: JobDetailsModalProps) {
  const { isSaved, isApplied } = job;
  return (
    <Dialog labelledBy="job-details-title" onClose={onClose}>
      <div className="flex items-start justify-between gap-3">
        <div className="flex items-center gap-3">
          <span
            aria-hidden="true"
            className="flex h-11 w-11 shrink-0 items-center justify-center rounded-[12px] bg-[#EEF2FF] text-[14px] font-bold text-[#4338CA]"
          >
            {job.monogram}
          </span>
          <div>
            <h2
              id="job-details-title"
              className="text-[17px] font-extrabold leading-snug text-[#111318]"
            >
              {job.title}
            </h2>
            <p className="text-[13px] text-[#5C6375]">
              {[job.company, job.city, job.workMode].filter(Boolean).join(' · ')}
            </p>
          </div>
        </div>
        <button
          type="button"
          onClick={onClose}
          aria-label="Close job details"
          className="flex h-8 w-8 shrink-0 cursor-pointer items-center justify-center rounded-lg text-[#687083] hover:bg-[#F3F4F8]"
        >
          <X className="h-4 w-4" />
        </button>
      </div>

      <p className="mt-4 text-[12.5px] font-semibold tabular-nums text-[#474E5F]">
        {[job.salary, job.experience, job.category, `Posted ${job.postedAgo}`]
          .filter(Boolean)
          .join(' · ')}
      </p>
      {job.summary && (
        <p className="mt-3.5 text-[13.5px] leading-relaxed break-words text-[#474E5F]">
          {job.summary}
        </p>
      )}

      {job.skills && (
        <>
          <p className="mt-4 mb-1.5 text-[12px] font-semibold text-[#646A7A]">Skills</p>
          <ul className="flex flex-wrap gap-1.5">
            {job.skills.map((skill) => (
              <li
                key={skill}
                className="rounded-md bg-[#F1F3FA] px-2.5 py-1 text-[12px] font-semibold text-[#23293A]"
              >
                {skill}
              </li>
            ))}
          </ul>
        </>
      )}

      {job.applyUrl && (
        <a
          href={job.applyUrl}
          target="_blank"
          rel="noopener noreferrer"
          className="mt-5 flex h-11 w-full items-center justify-center gap-2 rounded-[10px] bg-[#2563EB] px-4 text-[13.5px] font-semibold text-white hover:bg-[#1D4ED8]"
        >
          <span className="truncate">View and apply at {job.company}</span>
          <ExternalLink className="h-4 w-4 shrink-0" aria-hidden="true" />
        </a>
      )}

      {job.fromAdzuna && (
        <p className="mt-2 text-[12px] text-[#5C6375]">
          Found through{' '}
          <a
            href="https://www.adzuna.com"
            target="_blank"
            rel="noopener noreferrer"
            className="font-semibold underline"
          >
            The Adzuna API
          </a>
        </p>
      )}

      <div className="mt-5 flex items-center justify-between gap-3">
        <button
          type="button"
          aria-pressed={isSaved}
          onClick={onToggleSaved}
          className="inline-flex h-10 cursor-pointer items-center gap-1.5 rounded-[10px] border border-[#DCE0EB] px-4 text-[13px] font-semibold text-[#3B4254] hover:bg-[#F6F7FB]"
        >
          <Bookmark className={`h-4 w-4 ${isSaved ? 'fill-[#4F46E5] text-[#4F46E5]' : ''}`} />
          <span>{isSaved ? 'Saved' : 'Save job'}</span>
        </button>
        <button
          type="button"
          aria-pressed={isApplied}
          onClick={onToggleApplied}
          className={`inline-flex h-10 cursor-pointer items-center gap-2 rounded-[10px] px-5 text-[13px] font-semibold ${
            job.applyUrl
              ? 'border border-[#DCE0EB] text-[#3B4254] hover:bg-[#F6F7FB]'
              : 'bg-[#2563EB] text-white hover:bg-[#1D4ED8]'
          }`}
        >
          {isApplied && <CheckCircle2 className="h-4 w-4" aria-hidden="true" />}
          <span>{isApplied ? 'Applied' : 'Mark applied'}</span>
        </button>
      </div>
    </Dialog>
  );
}
