import { useEffect, useRef } from 'react';
import { Bookmark, CheckCircle2, X } from 'lucide-react';
import type { DashboardJob } from '../data/dashboardJobs';

interface JobDetailsModalProps {
  job: DashboardJob;
  isSaved: boolean;
  isApplied: boolean;
  onToggleSaved: () => void;
  onToggleApplied: () => void;
  onClose: () => void;
}

/** Job details. Closes with the close button, Escape, or a click outside. */
export function JobDetailsModal({
  job,
  isSaved,
  isApplied,
  onToggleSaved,
  onToggleApplied,
  onClose,
}: JobDetailsModalProps) {
  const dialogRef = useRef<HTMLDivElement>(null);
  const closeRef = useRef<HTMLButtonElement>(null);

  // Move focus into the dialog, and back to the job when it closes.
  useEffect(() => {
    const opener = document.activeElement as HTMLElement | null;
    closeRef.current?.focus();
    return () => opener?.focus();
  }, []);

  useEffect(() => {
    const handleKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
      if (e.key !== 'Tab') return;

      // Keep Tab inside the dialog.
      const buttons = dialogRef.current?.querySelectorAll('button');
      if (!buttons?.length) return;
      const first = buttons[0];
      const last = buttons[buttons.length - 1];
      if (e.shiftKey && document.activeElement === first) {
        e.preventDefault();
        last.focus();
      } else if (!e.shiftKey && document.activeElement === last) {
        e.preventDefault();
        first.focus();
      }
    };
    document.addEventListener('keydown', handleKey);
    return () => document.removeEventListener('keydown', handleKey);
  }, [onClose]);

  return (
    <div
      className="fixed inset-0 z-40 flex items-center justify-center bg-black/60 p-4 backdrop-blur-sm"
      onMouseDown={(e) => {
        if (e.target === e.currentTarget) onClose();
      }}
    >
      <div
        ref={dialogRef}
        role="dialog"
        aria-modal="true"
        aria-labelledby="job-details-title"
        className="max-h-full w-full max-w-[500px] overflow-y-auto rounded-[18px] bg-white p-6 text-[#14171F] shadow-2xl"
      >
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
                {job.company} · {job.city} · {job.workMode}
              </p>
            </div>
          </div>
          <button
            ref={closeRef}
            type="button"
            onClick={onClose}
            aria-label="Close job details"
            className="flex h-8 w-8 shrink-0 cursor-pointer items-center justify-center rounded-lg text-[#687083] hover:bg-[#F3F4F8]"
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        <p className="mt-4 text-[12.5px] font-semibold tabular-nums text-[#474E5F]">
          {[job.salary, job.experience, job.category, `Posted ${job.postedAgo}`].join(' · ')}
        </p>
        <p className="mt-3.5 text-[13.5px] leading-relaxed text-[#474E5F]">{job.summary}</p>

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
            className="inline-flex h-10 cursor-pointer items-center gap-2 rounded-[10px] bg-[#2563EB] px-5 text-[13px] font-semibold text-white hover:bg-[#1D4ED8]"
          >
            {isApplied && <CheckCircle2 className="h-4 w-4" aria-hidden="true" />}
            <span>{isApplied ? 'Applied' : 'Mark applied'}</span>
          </button>
        </div>
      </div>
    </div>
  );
}
