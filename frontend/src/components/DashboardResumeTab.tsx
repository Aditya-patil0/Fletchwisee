import { useRef, useState } from 'react';
import { FileText, Sparkles, Trash2, Upload } from 'lucide-react';
import { formatFileSize, readResumeFile } from '../lib/resume';
import { getDashboardStyles, type Theme } from '../lib/theme';
import type { ResumeFileData, SkillsCompaniesData } from './SkillsCompaniesStep';

interface DashboardResumeTabProps {
  theme: Theme;
  skillsCompanies: SkillsCompaniesData;
  /** Called with the new resume, or null when it is removed. */
  onResumeChange: (resume: ResumeFileData | null) => void;
}

/** Resume tab: add, replace or remove the resume. Tailoring is not built yet. */
export function DashboardResumeTab({
  theme,
  skillsCompanies,
  onResumeChange,
}: DashboardResumeTabProps) {
  const isLight = theme === 'light';
  const { panel, mutedText } = getDashboardStyles(theme);
  const [error, setError] = useState<string | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const { resume, skills } = skillsCompanies;

  const handleFile = (file: File | undefined) => {
    if (!file) return;
    const result = readResumeFile(file);
    if ('error' in result) {
      setError(result.error);
      return;
    }
    setError(null);
    onResumeChange(result.resume);
  };

  const openFilePicker = () => inputRef.current?.click();

  return (
    <div className="mx-auto flex w-full max-w-[1060px] flex-col gap-4">
      <h1 className="text-[20px] font-extrabold tracking-[-0.02em]">Resume</h1>

      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        <section className={`rounded-[16px] border p-5 backdrop-blur-sm ${panel}`}>
          <h2 className="text-[14.5px] font-bold">Your resume</h2>
          <p className={`mt-0.5 text-[12px] ${mutedText}`}>PDF, DOC or DOCX, up to 5 MB</p>

          <input
            ref={inputRef}
            type="file"
            aria-label="Resume file"
            accept=".pdf,.doc,.docx"
            onChange={(e) => {
              handleFile(e.target.files?.[0]);
              // Lets the same file be chosen again.
              e.target.value = '';
            }}
            className="hidden"
          />

          {resume ? (
            <div
              className={`mt-4 flex items-center justify-between gap-3 rounded-[12px] border p-3.5 ${
                isLight ? 'border-[#DFDAFA] bg-[#F8F6FE]' : 'border-white/[0.1] bg-white/[0.04]'
              }`}
            >
              <div className="flex min-w-0 items-center gap-3">
                <FileText aria-hidden="true" className="h-5 w-5 shrink-0 text-[#8B5CF6]" />
                <div className="min-w-0">
                  <p className="truncate text-[13px] font-bold">{resume.name}</p>
                  <p className={`text-[11.5px] tabular-nums ${mutedText}`}>
                    {formatFileSize(resume.sizeBytes)}
                  </p>
                </div>
              </div>
              <div className="flex shrink-0 items-center gap-1.5">
                <button
                  type="button"
                  onClick={openFilePicker}
                  className={`cursor-pointer rounded-lg border border-[#7C3AED]/45 px-2.5 py-1.5 text-[11.5px] font-semibold hover:bg-[#7C3AED]/10 ${
                    isLight ? 'text-[#6D28D9]' : 'text-[#C4B5FD]'
                  }`}
                >
                  Replace
                </button>
                <button
                  type="button"
                  aria-label="Remove resume"
                  onClick={() => {
                    setError(null);
                    onResumeChange(null);
                  }}
                  className={`flex h-8 w-8 cursor-pointer items-center justify-center rounded-lg hover:bg-[#DC2626]/15 ${mutedText}`}
                >
                  <Trash2 className="h-4 w-4" />
                </button>
              </div>
            </div>
          ) : (
            <button
              type="button"
              onClick={openFilePicker}
              className={`mt-4 flex w-full cursor-pointer flex-col items-center justify-center gap-2 rounded-[12px] border border-dashed p-6 text-[13px] font-bold transition-colors ${
                isLight
                  ? 'border-[#C4B5FD] bg-[#FAF8FF] hover:bg-[#F3EEFF]'
                  : 'border-[#8B5CF6]/40 bg-white/[0.03] hover:bg-white/[0.06]'
              }`}
            >
              <Upload aria-hidden="true" className="h-6 w-6 text-[#8B5CF6]" />
              Upload resume
            </button>
          )}

          {error && (
            <p
              role="alert"
              className={`mt-2 text-[12px] font-medium ${isLight ? 'text-[#DC2626]' : 'text-[#FCA5A5]'}`}
            >
              {error}
            </p>
          )}

          <h3 className={`mt-5 text-[12px] font-semibold ${mutedText}`}>Your skills</h3>
          <ul className="mt-2 flex flex-wrap gap-1.5">
            {skills.map((skill) => (
              <li
                key={skill}
                className={`rounded-md px-2.5 py-1 text-[11.5px] font-semibold ${
                  isLight ? 'bg-[#EFEBFD] text-[#4338CA]' : 'bg-white/[0.08] text-[#DDD6FE]'
                }`}
              >
                {skill}
              </li>
            ))}
          </ul>
        </section>

        <section
          className={`flex flex-col items-center justify-center rounded-[16px] border p-8 text-center backdrop-blur-sm ${panel}`}
        >
          <Sparkles aria-hidden="true" className="h-7 w-7 text-[#8B5CF6]" />
          <h2 className="mt-3 text-[15px] font-bold">Resume tailoring</h2>
          <p className={`mt-1 max-w-[300px] text-[12.5px] ${mutedText}`}>
            Adapt your resume to a job before you apply.
          </p>
          <span
            className={`mt-3 rounded-full px-2.5 py-1 text-[11px] font-semibold ${
              isLight ? 'bg-[#EDE9FE] text-[#6D28D9]' : 'bg-[#5B21B6]/50 text-[#DDD6FE]'
            }`}
          >
            Coming soon
          </span>
        </section>
      </div>
    </div>
  );
}
